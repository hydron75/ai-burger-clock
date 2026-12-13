using AppKit;
using CoreGraphics;
using Foundation;

namespace AiBurgerClock;

// Left-click popover in the Windows panel order: schedule, provider cards, quotas, check times,
// buttons, feedback, options. Text and tones come from the shared panel models; this file only
// lays them out with AppKit and maps tones to system colors.
internal sealed class MacStatusPanel : IDisposable
{
    internal const int PanelWidth = 380;
    private const int Inset = 14;
    private const int ContentWidth = PanelWidth - Inset * 2;
    private const int CardPadding = 8;
    // Quota area grows with its boxes up to this height. 340pt was sized for three boxes with usage bars (ChatGPT, Claude,
    // Gemini: about 326pt). There are five boxes now (ChatGPT, Claude, Gemini, Antigravity, xAI); the limit stays and the
    // quota area scrolls instead of growing the popover whenever the boxes exceed it.
    private const int MaximumQuotaHeight = 340;
    // On a short screen the quota area gives up height first, down to about one box. Below that the whole panel
    // scrolls (four provider cards plus a box do not fit a 1024x640 screen), with the quota area at its full height.
    private const int MinimumQuotaHeight = 90;
    // Room kept for the popover arrow and the gap below the menu bar.
    private const int ScreenMargin = 24;
    internal const string DefaultFeedback = "Provider 카드 클릭: 공식 페이지 · 우클릭: 기록";
    // The link of the Google AI card's detail tip (the same wording as the Windows popup).
    internal const string AiStudioLinkLabel = "AI Studio 공식 상태 페이지 열기";
    private readonly MacDetailTip.Link aiStudioLink;

    private readonly NSPopover popover;
    private readonly NSView content;
    private readonly NSScrollView pageScroll;
    private readonly NSView page;
    private readonly NSStackView root;
    private readonly NSLayoutConstraint quotaHeight;
    private readonly NSTextField title;
    private readonly NSTextField quotaTitle;
    private nfloat availableHeight = 760;
    private readonly NSTextField state;
    private readonly NSTextField countdown;
    private readonly NSTextField next;
    private readonly NSTextField timeZone;
    private readonly NSTextField checkedCaption;
    private readonly NSTextField feedback;
    private readonly NSButton refresh;
    private readonly NSButton holiday;
    private readonly NSButton autoStart;
    private readonly NSScrollView quotaScroll;
    private readonly NSStackView quotaStack;
    private readonly Dictionary<ProviderKind, Card> cards = [];
    private readonly Dictionary<QuotaProvider, QuotaViews> quotas = [];
    // Rows hidden from accessibility because their bar speaks the whole row.
    private readonly HashSet<QuotaRowView> spokenByBar = [];
    private string quotaLayoutKey = "";
    private string shownStorageError = "";
    // API credits: a section of its own below the check times (which belong to the status checks, not to the manual
    // credit read), above the buttons; in the panel only while a source is on.
    private NSStackView? creditSection;
    private string creditLayoutKey = "";
    private readonly List<CreditViews> credits = [];

    private sealed record Card(CardView View, NSTextField Heading, NSTextField Official, NSTextField Reason, NSMenu Menu);
    // One box per shared section; its rows and bars are cached by row ID (unique within a box, the placeholder included).
    private sealed record QuotaViews(CardView Box, NSTextField Heading, NSTextField? Scope,
        Dictionary<string, QuotaRowView> Rows, Dictionary<string, UsageBarView> Bars, NSTextField Metadata);
    private sealed record CreditBarViews(QuotaRowView Row, UsageBarView Bar);
    private sealed record CreditViews(ApiCreditProvider Provider, CardView Box, NSTextField Heading, NSTextField Value,
        IReadOnlyList<CreditBarViews> Bars, NSTextField? Overflow);

    internal MacStatusPanel(Action requestRefresh, Action showStatistics, Action<bool> changeHoliday,
        Action<bool> changeAutoStart, Action<ProviderKind> openPage, Action openAiStudio,
        Action<ProviderKind, UsageEventType, bool> record, bool smoke)
    {
        this.smoke = smoke;
        aiStudioLink = new(AiStudioLinkLabel, ProviderStatusPages.AiStudio.AbsoluteUri, openAiStudio);
        root = Stack(vertical: true, spacing: 3);
        root.EdgeInsets = new NSEdgeInsets(12, Inset, 12, Inset);
        root.WidthAnchor.ConstraintEqualTo(PanelWidth).Active = true;

        // Alignment rule: section titles sit on the outer edge; items sit in boxes whose text starts
        // CardPadding further in. Provider cards and quota boxes share the same box and padding.
        title = Add(Line(StatusPanelModel.Title, 11, bold: true));
        title.TextColor = NSColor.SecondaryLabel;
        state = Add(Line("", 22, bold: true));
        countdown = Add(Line("", 15));
        next = Add(Line("", 12));
        timeZone = Add(Line("", 11));
        timeZone.TextColor = NSColor.SecondaryLabel;
        root.SetCustomSpacing(10, timeZone);

        foreach (ProviderKind provider in Enum.GetValues<ProviderKind>())
        {
            var card = CreateCard(provider, openPage, record);
            cards.Add(provider, card);
            root.AddArrangedSubview(card.View);
            root.SetCustomSpacing(6, card.View);
        }
        // The last provider card (xAI) ends the card group; the quota title follows with the wider gap.
        root.SetCustomSpacing(10, cards[Enum.GetValues<ProviderKind>()[^1]].View);

        quotaTitle = Add(Line(QuotaPanelModel.AccessibleName, 13, bold: true));
        root.SetCustomSpacing(6, quotaTitle);
        quotaStack = Stack(vertical: true, spacing: 6);
        var document = new FlippedView { TranslatesAutoresizingMaskIntoConstraints = false };
        document.AddSubview(quotaStack);
        Pin(quotaStack, document, 0, 0);
        quotaScroll = new NSScrollView
        {
            HasVerticalScroller = true, AutohidesScrollers = true, DrawsBackground = false,
            TranslatesAutoresizingMaskIntoConstraints = false, DocumentView = document
        };
        var clip = quotaScroll.ContentView;
        document.LeadingAnchor.ConstraintEqualTo(clip.LeadingAnchor).Active = true;
        document.TrailingAnchor.ConstraintEqualTo(clip.TrailingAnchor).Active = true;
        document.TopAnchor.ConstraintEqualTo(clip.TopAnchor).Active = true;
        quotaScroll.WidthAnchor.ConstraintEqualTo(ContentWidth).Active = true;
        quotaHeight = quotaScroll.HeightAnchor.ConstraintEqualTo(0);
        quotaHeight.Active = true;
        root.AddArrangedSubview(quotaScroll);
        root.SetCustomSpacing(8, quotaScroll);

        checkedCaption = Add(Line(StatusPanelModel.WaitingCaption, 11, lines: 2));
        root.SetCustomSpacing(8, checkedCaption);
        refresh = PushButton("Refresh", requestRefresh);
        var buttons = Stack(vertical: false, spacing: 8);
        buttons.AddArrangedSubview(refresh);
        buttons.AddArrangedSubview(PushButton("Statistics", showStatistics));
        root.AddArrangedSubview(buttons);
        root.SetCustomSpacing(6, buttons);
        feedback = Add(Line(DefaultFeedback, 11, lines: 2));
        feedback.TextColor = NSColor.SecondaryLabel;
        feedback.ToolTip = DefaultFeedback;
        root.SetCustomSpacing(6, feedback);

        holiday = Add(Checkbox(StatusPanelModel.HolidayOption, () => changeHoliday(holiday!.State == NSCellStateValue.On)));
        holiday.ToolTip = StatusPanelModel.HolidayOptionDetail;
        holiday.Enabled = false;
        autoStart = Add(Checkbox("로그인 시 자동 실행", () => changeAutoStart(autoStart!.State == NSCellStateValue.On)));
        autoStart.Enabled = !smoke;

        // Opaque background under the stack: the default popover material is translucent.
        content = new BackgroundView();
        // The stack sits in a scroll view: when the screen is too short for the cards, the quota area and the
        // controls, the whole panel scrolls instead of being cut off. Overlay scrollers take no width, so the
        // stack keeps exactly PanelWidth.
        page = new FlippedView { TranslatesAutoresizingMaskIntoConstraints = false };
        page.AddSubview(root);
        Pin(root, page, 0, 0);
        pageScroll = new NSScrollView
        {
            HasVerticalScroller = true, HasHorizontalScroller = false, AutohidesScrollers = true, DrawsBackground = false,
            ScrollerStyle = NSScrollerStyle.Overlay, VerticalScrollElasticity = NSScrollElasticity.None,
            HorizontalScrollElasticity = NSScrollElasticity.None,
            TranslatesAutoresizingMaskIntoConstraints = false, DocumentView = page
        };
        var pageClip = pageScroll.ContentView;
        page.LeadingAnchor.ConstraintEqualTo(pageClip.LeadingAnchor).Active = true;
        page.TrailingAnchor.ConstraintEqualTo(pageClip.TrailingAnchor).Active = true;
        page.TopAnchor.ConstraintEqualTo(pageClip.TopAnchor).Active = true;
        content.AddSubview(pageScroll);
        Pin(pageScroll, content, 0, 0);
        popover = new NSPopover
        {
            Behavior = NSPopoverBehavior.Transient,
            // A smoke run checks Shown right after Show/Close; animation would delay the state change.
            Animates = !smoke,
            ContentViewController = new NSViewController { View = content }
        };
        NSNotificationCenter.DefaultCenter.AddObserver(NSPopover.DidCloseNotification, _ => MacDetailTip.Hide(), popover);
    }

    internal bool IsShown => popover.Shown;

    // A smoke run never activates the app or takes key focus (see MacScreenGuard); only a real status-item click does.
    private readonly bool smoke;

    internal void Show(NSView anchor)
    {
        // A status-item click does not activate an accessory app, and a popover in an inactive app is
        // not key: tooltips stay hidden and checkboxes draw gray until the first click inside it.
        // Activate the app explicitly and make the popover window key as soon as it is shown.
        // Not in a smoke run: there is no click, and taking the focus away from the user's apps (a full-screen one
        // above all) is what the smoke must not do.
        if (!smoke)
        {
#pragma warning disable CA1422 // Cooperative Activate() alone left the app inactive on macOS 27.
            NSApplication.SharedApplication.ActivateIgnoringOtherApps(true);
#pragma warning restore CA1422
        }
        // Fit the screen under the clicked menu bar, not a fixed maximum.
        NSScreen? screen = anchor.Window?.Screen ?? NSScreen.MainScreen;
        if (screen is not null) availableHeight = screen.VisibleFrame.Height - ScreenMargin;
        FitContent();
        popover.Show(anchor.Bounds, anchor, NSRectEdge.MinYEdge);
        if (!smoke) popover.ContentViewController.View.Window?.MakeKeyWindow();
    }

    internal NSWindow? Window => popover.Shown ? popover.ContentViewController.View.Window : null;

    // The quota area fits its boxes (no gap, no scroll) unless the screen is too short; then it alone
    // shrinks and scrolls (down to MinimumQuotaHeight) so the rest of the popover is never cut off. If that is
    // still too tall, the quota area keeps its full height and the whole panel scrolls (one scroller, no nesting).
    private void FitContent()
    {
        nfloat quota = (nfloat)Math.Min(MaximumQuotaHeight, Math.Ceiling(quotaStack.FittingSize.Height));
        quotaHeight.Constant = quota;
        content.LayoutSubtreeIfNeeded();
        nfloat height = (nfloat)Math.Ceiling(root.FittingSize.Height);
        if (height > availableHeight && quota - (height - availableHeight) >= MinimumQuotaHeight)
        {
            quotaHeight.Constant = quota - (height - availableHeight);
            content.LayoutSubtreeIfNeeded();
            height = (nfloat)Math.Ceiling(root.FittingSize.Height);
        }
        nfloat visible = (nfloat)Math.Min(height, availableHeight);
        popover.ContentSize = new CGSize(PanelWidth, visible);
        // Smoke with the popover not shown (screen checks skipped): give the content the size the popover would,
        // so the layout checks run on real frames without a window.
        if (smoke && !popover.Shown)
        {
            content.Frame = new CGRect(0, 0, PanelWidth, visible);
            content.LayoutSubtreeIfNeeded();
        }
    }

    // Smoke: lay the popover out for a given usable screen height and return its content size.
    internal CGSize FitFor(nfloat usableHeight)
    {
        availableHeight = usableHeight;
        FitContent();
        return popover.ContentSize;
    }

    internal void Close()
    {
        MacDetailTip.Hide();
        if (popover.Shown) popover.Close();
    }

    // Called every second while the popover is open. Text and tooltips are written only when they
    // change: reassigning an unchanged tooltip closes it while it is being read.
    internal void Update(ScheduleSnapshot snapshot, IReadOnlyList<ProviderStatus> states,
        IReadOnlyList<QuotaState> quotaStates, bool refreshing, DateTimeOffset? due, string storageError,
        IReadOnlyDictionary<QuotaProvider, QuotaEarlyResetAlert>? recentEarlyResets = null,
        ApiCreditSectionText? creditText = null)
    {
        var schedule = StatusPanelModel.Schedule(snapshot);
        SetText(state, schedule.State);
        SetColor(state, MacControls.Color(schedule.StateTone));
        SetText(countdown, schedule.Countdown);
        SetText(next, schedule.Next);
        SetTip(next, schedule.NextDetail);
        SetText(timeZone, schedule.TimeZone);
        SetTip(timeZone, schedule.TimeZoneDetail);

        bool hasAiStudio = states.Any(item => item.Provider == ProviderKind.Gemini && item.GoogleSources is not null);
        foreach (ProviderCardText text in StatusPanelModel.Cards(states, snapshot.State))
        {
            Card card = cards[text.Provider];
            SetText(card.Heading, text.Heading);
            SetColor(card.Heading, MacControls.Color(text.HeadingTone));
            if (card.View.AccessibilityLabel != text.Heading) card.View.AccessibilityLabel = text.Heading;
            SetText(card.Official, text.Official);
            SetText(card.Reason, text.Reason);
            // One fixed-width shared detail for the whole card (the card's tracking area covers its lines). The card
            // click still opens the Workspace page; the AI Studio page is the detail's own link.
            card.View.Link = hasAiStudio && text.Provider == ProviderKind.Gemini ? aiStudioLink : null;
            SetDetail(card.View, text.Detail);
        }

        UpdateQuotas(quotaStates, snapshot.NowUtc, recentEarlyResets);
        UpdateCredits(creditText);
        SetText(checkedCaption, StatusPanelModel.CheckedCaption(states, refreshing, due));
        refresh.Enabled = !refreshing;
        // Show a storage error only when it changes, so it does not overwrite later save/setting
        // feedback, and clear it once storage recovers (the Windows behavior).
        if (storageError != shownStorageError)
        {
            if (storageError.Length > 0) SetFeedback(storageError, error: true);
            else if (feedback.StringValue == shownStorageError) SetFeedback(DefaultFeedback);
            shownStorageError = storageError;
        }
    }

    private void UpdateQuotas(IReadOnlyList<QuotaState> states, DateTimeOffset now,
        IReadOnlyDictionary<QuotaProvider, QuotaEarlyResetAlert>? recentEarlyResets)
    {
        IReadOnlyList<QuotaSectionText> sections = QuotaPanelModel.Sections(states, now, recentEarlyResets);
        // Shared structural key (counts and length-prefixed IDs): window IDs are opaque, so a delimiter-joined key
        // could call two different structures the same and leave stale rows. Values and text do not change it.
        string key = QuotaPanelModel.LayoutKey(sections);
        if (key != quotaLayoutKey)
        {
            quotaLayoutKey = key;
            foreach (NSView view in quotaStack.ArrangedSubviews)
            {
                quotaStack.RemoveView(view);
                view.RemoveFromSuperview();
            }
            quotas.Clear();
            spokenByBar.Clear();
            foreach (QuotaSectionText section in sections)
            {
                // Same box as a provider card, without click, hover or menu: quotas are read-only.
                var (box, lines) = Box(press: null);
                var heading = QuotaLine(lines, 12, bold: true);
                var scope = section.Scope is null ? null : QuotaLine(lines, 11);
                // One usage bar under each row that has a value; a waiting or failed row has none.
                var rows = new Dictionary<string, QuotaRowView>();
                var bars = new Dictionary<string, UsageBarView>();
                foreach (QuotaLine row in section.Rows)
                {
                    var rowField = rows[row.WindowId] = new QuotaRowView(ContentWidth - CardPadding * 2);
                    lines.AddArrangedSubview(rowField);
                    if (row.UsedPercent is null) continue;
                    // The bar is this row's single accessibility element (see UsageBarView); hide the text
                    // fields explicitly, once per layout: a standard text field reads as not-an-element
                    // through the property by default, so the default cannot be relied on.
                    rowField.HideFromAccessibility();
                    spokenByBar.Add(rowField);
                    var bar = new UsageBarView(ContentWidth - CardPadding * 2);
                    lines.AddArrangedSubview(bar);
                    lines.SetCustomSpacing(3, bar);
                    bars[row.WindowId] = bar;
                }
                var metadata = QuotaLine(lines, 10);
                // Hidden before the refit below, so the quota area is measured without the blank line (see Apply further down).
                metadata.Hidden = section.Metadata.Text.Length == 0;
                quotaStack.AddArrangedSubview(box);
                quotas[section.Provider] = new(box, heading, scope, rows, bars, metadata);
            }
            // Box count or rows changed: refit so no gap is left above the check times.
            FitContent();
        }
        bool metadataVisibilityChanged = false;
        foreach (QuotaSectionText section in sections)
        {
            QuotaViews views = quotas[section.Provider];
            // One Provider detail for the whole box (its tracking area covers the lines and bars); VoiceOver gets it as help on the box and the bars.
            string detail = section.Detail;
            SetDetail(views.Box, detail);
            Apply(views.Heading, section.Heading);
            if (views.Scope is not null && section.Scope is not null) Apply(views.Scope, section.Scope);
            foreach (QuotaLine row in section.Rows)
            {
                views.Rows[row.WindowId].Apply(row, MacControls.Color(row.Tone));
                if (views.Bars.TryGetValue(row.WindowId, out UsageBarView? bar) && row.UsedPercent is { } used)
                {
                    // One element per row: the bar speaks "row text. comparison"; its text field is hidden.
                    SetSpoken(bar, SpokenRow(row));
                    // Previous and elapsed values are shown muted, never in the provider color, and
                    // never with a time comparison (the shared model already gives null for them).
                    bool muted = row.Tone == PanelTone.Muted;
                    bar.Set(used, muted ? null : row.ElapsedPercent,
                        muted ? MacControls.QuotaBarPreviousColor(section.Provider) : MacControls.QuotaBarColor(section.Provider));
                    SetHelp(bar, detail);
                }
            }
            Apply(views.Metadata, section.Metadata);
            // A box whose shared metadata line is empty (an off or fixed notice) shows no blank line under its row:
            // a hidden arranged subview takes no room in the stack.
            bool hideMetadata = section.Metadata.Text.Length == 0;
            if (views.Metadata.Hidden != hideMetadata)
            {
                views.Metadata.Hidden = hideMetadata;
                metadataVisibilityChanged = true;
            }
        }
        // The boxes got taller or shorter without a structure change: refit so no gap is left below them.
        if (metadataVisibilityChanged) FitContent();
    }

    private static QuotaProvider CreditBarProvider(ApiCreditProvider provider) => provider switch
    {
        ApiCreditProvider.Claude => QuotaProvider.Claude,
        ApiCreditProvider.OpenAI => QuotaProvider.Codex,
        ApiCreditProvider.GoogleAi => QuotaProvider.Gemini,
        _ => QuotaProvider.Codex
    };

    private static (NSTextField Heading, NSTextField Value) CreditHeaderWithSummary(NSStackView lines, string nameText, int textWidth)
    {
        var heading = new NSTextField
        {
            StringValue = nameText, Editable = false, Selectable = false, Bordered = false, Bezeled = false,
            DrawsBackground = false, Font = MacControls.Font(12, bold: true), TextColor = NSColor.Label,
            UsesSingleLineMode = true, MaximumNumberOfLines = 1, LineBreakMode = NSLineBreakMode.Clipping,
            TranslatesAutoresizingMaskIntoConstraints = false
        };
        var value = new NSTextField
        {
            StringValue = "", Editable = false, Selectable = false, Bordered = false, Bezeled = false,
            DrawsBackground = false, Font = MacControls.Font(10, false), TextColor = NSColor.Label,
            Alignment = NSTextAlignment.Right, UsesSingleLineMode = true, MaximumNumberOfLines = 1,
            LineBreakMode = NSLineBreakMode.TruncatingTail, TranslatesAutoresizingMaskIntoConstraints = false
        };
        nfloat headingWidth = (nfloat)Math.Ceiling(heading.IntrinsicContentSize.Width);
        nfloat headerHeight = (nfloat)Math.Ceiling(heading.IntrinsicContentSize.Height);
        var header = new NSView { TranslatesAutoresizingMaskIntoConstraints = false };
        header.AddSubview(heading);
        header.AddSubview(value);
        NSLayoutConstraint.ActivateConstraints([
            header.WidthAnchor.ConstraintEqualTo(textWidth),
            header.HeightAnchor.ConstraintEqualTo(headerHeight),
            heading.LeadingAnchor.ConstraintEqualTo(header.LeadingAnchor),
            heading.TopAnchor.ConstraintEqualTo(header.TopAnchor),
            heading.BottomAnchor.ConstraintEqualTo(header.BottomAnchor),
            heading.WidthAnchor.ConstraintEqualTo(headingWidth),
            value.LeadingAnchor.ConstraintEqualTo(heading.TrailingAnchor, 6),
            value.TrailingAnchor.ConstraintEqualTo(header.TrailingAnchor),
            value.CenterYAnchor.ConstraintEqualTo(heading.CenterYAnchor)]);
        lines.AddArrangedSubview(header);
        lines.SetCustomSpacing(3, header);
        return (heading, value);
    }

    // Read-only boxes like the quota boxes: name, summary/bars, optional overflow notice and the shared detail tip.
    // Rebuilt whenever ApiCreditPanelModel.LayoutKey changes so bar count or overflow changes leave no blank space.
    private void UpdateCredits(ApiCreditSectionText? section)
    {
        string key = ApiCreditPanelModel.LayoutKey(section);
        bool refit = false;
        if (key != creditLayoutKey)
        {
            creditLayoutKey = key;
            if (creditSection is not null)
            {
                root.RemoveView(creditSection);
                creditSection.RemoveFromSuperview();
                creditSection = null;
                credits.Clear();
                refit = true;
            }
            if (section is not null)
            {
                creditSection = Stack(vertical: true, spacing: 6);
                creditSection.AddArrangedSubview(Line(section.Heading, 13, bold: true));
                int textWidth = ContentWidth - CardPadding * 2;
                foreach (ApiCreditRowText row in section.Rows)
                {
                    var (box, lines) = Box(press: null);
                    NSTextField heading;
                    NSTextField value;
                    var barViews = new List<CreditBarViews>(row.Bars.Count);
                    if (row.Bars.Count > 0)
                    {
                        (heading, value) = CreditHeaderWithSummary(lines, row.NameText, textWidth);
                        foreach (ApiCreditBarText _ in row.Bars)
                        {
                            var rowView = new QuotaRowView(textWidth);
                            // The bar is this row's single VoiceOver element (matching quota bars).
                            rowView.HideFromAccessibility();
                            lines.AddArrangedSubview(rowView);
                            var bar = new UsageBarView(textWidth);
                            lines.AddArrangedSubview(bar);
                            lines.SetCustomSpacing(3, bar);
                            barViews.Add(new(rowView, bar));
                        }
                    }
                    else
                    {
                        heading = QuotaLine(lines, 12, bold: true);
                        // The value line may wrap (an expired notice with its check time).
                        value = Line("", 11, width: textWidth);
                        value.UsesSingleLineMode = false;
                        value.MaximumNumberOfLines = 2;
                        value.LineBreakMode = NSLineBreakMode.ByWordWrapping;
                        lines.AddArrangedSubview(value);
                    }
                    NSTextField? overflow = null;
                    if (row.OverflowBarCount > 0)
                    {
                        overflow = QuotaLine(lines, 10);
                        overflow.TextColor = NSColor.SecondaryLabel;
                    }
                    creditSection.AddArrangedSubview(box);
                    credits.Add(new(row.Provider, box, heading, value, barViews, overflow));
                }
                root.InsertArrangedSubview(creditSection, Array.IndexOf(root.ArrangedSubviews, checkedCaption) + 1);
                root.SetCustomSpacing(8, creditSection);
                refit = true;
            }
        }
        for (int i = 0; section is not null && i < section.Rows.Count; i++)
        {
            ApiCreditRowText row = section.Rows[i];
            CreditViews views = credits[i];
            if (views.Bars.Count == 0 && views.Value.StringValue != row.ValueText) refit = true;
            SetText(views.Heading, row.NameText);
            SetText(views.Value, row.ValueText);
            SetColor(views.Value, MacControls.Color(row.Tone));
            SetDetail(views.Box, row.Detail);
            QuotaProvider barProvider = CreditBarProvider(row.Provider);
            for (int j = 0; j < views.Bars.Count; j++)
            {
                ApiCreditBarText barModel = row.Bars[j];
                CreditBarViews barView = views.Bars[j];
                barView.Row.Apply(barModel.Text, barModel.LabelText, barModel.ValueText, MacControls.Color(barModel.Tone));
                bool muted = barModel.Tone == PanelTone.Muted;
                barView.Bar.Set(barModel.UsedPercent, muted ? null : barModel.ElapsedPercent,
                    muted ? MacControls.QuotaBarPreviousColor(barProvider) : MacControls.QuotaBarColor(barProvider));
                SetSpoken(barView.Bar, barModel.ReadingText);
                SetHelp(barView.Bar, row.Detail);
            }
            if (views.Overflow is { } overflowField)
                SetText(overflowField, ApiCreditPanelModel.FormatOverflowText(row.OverflowBarCount));
        }
        if (refit) FitContent();
    }

    // Smoke: the section stays below the check times, so that they are not read as the credit's.
    internal bool CreditBelowCheckTimes => creditSection is not null &&
        Array.IndexOf(root.ArrangedSubviews, creditSection) > Array.IndexOf(root.ArrangedSubviews, checkedCaption);

    // Smoke: the credit boxes as drawn.
    internal IReadOnlyList<(NSView Box, string Heading, string Value, string Detail, bool Interactive)> CreditBoxes =>
        credits.Select(item => ((NSView)item.Box, item.Heading.StringValue, item.Value.StringValue, item.Box.Detail,
            item.Box.IsInteractive || item.Box.Menu is not null || item.Box.GestureRecognizers.Length > 0)).ToArray();

    internal sealed record CreditBarSnapshot(
        string FullText,
        string VisibleName,
        string VisibleValue,
        bool Split,
        bool ValueFits,
        bool RowHiddenFromAccessibility,
        double Fraction,
        double? ElapsedPercent,
        nfloat FilledWidth,
        nfloat ElapsedWidth,
        nfloat MarkerLeft,
        nfloat MarkerWidth,
        nfloat BarWidth,
        NSColor FillColor,
        string SpokenLabel,
        string? Help,
        bool Interactive);

    internal string CreditLayoutKey => creditLayoutKey;

    internal IReadOnlyList<CreditBarSnapshot> CreditBars(ApiCreditProvider provider)
    {
        CreditViews views = credits.Single(item => item.Provider == provider);
        return views.Bars.Select(item => new CreditBarSnapshot(
            item.Row.FullText,
            item.Row.VisibleName,
            item.Row.VisibleValue,
            item.Row.Split,
            item.Row.ValueFits,
            !item.Row.IsAccessibilityElement && !item.Row.HasAccessibilityLabel,
            item.Bar.Fraction,
            item.Bar.ElapsedPercent,
            item.Bar.FilledWidth,
            item.Bar.ElapsedWidth,
            item.Bar.MarkerLeft,
            item.Bar.MarkerWidth,
            item.Bar.Frame.Width,
            item.Bar.FillColor,
            item.Bar.AccessibilityLabel ?? "",
            item.Bar.AccessibilityHelp,
            item.Bar.GestureRecognizers.Length > 0 || item.Bar.Menu is not null)).ToArray();
    }

    internal string? CreditOverflowText(ApiCreditProvider provider) =>
        credits.Single(item => item.Provider == provider).Overflow?.StringValue;

    private static NSTextField QuotaLine(NSStackView box, int size, bool bold = false)
    {
        var line = Line("", size, bold, width: ContentWidth - CardPadding * 2);
        box.AddArrangedSubview(line);
        return line;
    }

    private static void Apply(NSTextField field, QuotaLine line)
    {
        SetText(field, line.Text);
        SetColor(field, MacControls.Color(line.Tone));
    }

    internal void SetHoliday(bool enabled, bool ready)
    {
        holiday.State = enabled ? NSCellStateValue.On : NSCellStateValue.Off;
        holiday.Enabled = ready;
    }

    internal void SetAutoStart(bool enabled, string detail)
    {
        autoStart.State = enabled ? NSCellStateValue.On : NSCellStateValue.Off;
        autoStart.Title = detail switch
        {
            "자동 실행: 시스템 설정 승인 필요" => "자동 실행: 승인 필요",
            "자동 실행: .app 설치 위치 확인 필요" => "자동 실행: .app 위치 확인 필요",
            _ => detail
        };
        autoStart.ToolTip = detail + "\n.app를 고정된 위치에 둔 뒤 켜세요. 시스템 설정 → 일반 → 로그인 항목에서 승인 상태를 확인할 수 있습니다.";
    }

    internal void SetFeedback(string text, bool error = false)
    {
        SetText(feedback, text);
        feedback.TextColor = error ? NSColor.SystemRed : NSColor.SecondaryLabel;
        SetTip(feedback, text);
    }

    // Built from the shared item list; AppKit shows a view's Menu on right-click and control-click.
    internal static NSMenu RecordMenu(ProviderKind provider, Action<ProviderKind, UsageEventType, bool> record)
    {
        var menu = new NSMenu { AutoEnablesItems = false };
        foreach (RecordMenuItem? item in UsageMeasurementFactory.MenuItems)
            menu.AddItem(item is null ? NSMenuItem.SeparatorItem
                : new NSMenuItem(item.Text, (_, _) => record(provider, item.Type, item.WithNote)));
        return menu;
    }

    private Card CreateCard(ProviderKind provider, Action<ProviderKind> openPage,
        Action<ProviderKind, UsageEventType, bool> record)
    {
        // The whole card opens the official page; a label heading keeps one click target. All four cards share one layout.
        var (view, stack) = Box(press: () => openPage(provider));
        int textWidth = ContentWidth - CardPadding * 2;
        var heading = Line(ProviderNames.Provider(provider), 13, bold: true, width: textWidth);
        var official = Line("", 11, width: textWidth);
        var reason = Line("", 11, width: textWidth);
        reason.TextColor = NSColor.SecondaryLabel;
        stack.AddArrangedSubview(heading);
        stack.AddArrangedSubview(official);
        stack.AddArrangedSubview(reason);
        NSMenu menu = RecordMenu(provider, record);
        foreach (NSView child in new NSView[] { view, heading, official, reason }) child.Menu = menu;
        return new(view, heading, official, reason, menu);
    }

    // A rounded box with the shared inner padding; provider cards and quota boxes both use it.
    private static (CardView Box, NSStackView Lines) Box(Action? press)
    {
        var view = new CardView(press);
        view.WidthAnchor.ConstraintEqualTo(ContentWidth).Active = true;
        var stack = Stack(vertical: true, spacing: 1);
        view.AddSubview(stack);
        Pin(stack, view, CardPadding, 6);
        return (view, stack);
    }

    private T Add<T>(T view) where T : NSView
    {
        root.AddArrangedSubview(view);
        return view;
    }

    private static NSStackView Stack(bool vertical, nfloat spacing) => new()
    {
        Orientation = vertical ? NSUserInterfaceLayoutOrientation.Vertical : NSUserInterfaceLayoutOrientation.Horizontal,
        Alignment = vertical ? NSLayoutAttribute.Leading : NSLayoutAttribute.CenterY,
        Spacing = spacing,
        TranslatesAutoresizingMaskIntoConstraints = false
    };

    private static void Pin(NSView child, NSView parent, nfloat horizontal, nfloat vertical)
    {
        child.LeadingAnchor.ConstraintEqualTo(parent.LeadingAnchor, horizontal).Active = true;
        child.TrailingAnchor.ConstraintEqualTo(parent.TrailingAnchor, -horizontal).Active = true;
        child.TopAnchor.ConstraintEqualTo(parent.TopAnchor, vertical).Active = true;
        child.BottomAnchor.ConstraintEqualTo(parent.BottomAnchor, -vertical).Active = true;
    }

    // Not selectable: a selectable label would show its own Copy menu instead of the card's record menu.
    private static NSTextField Line(string text, int size, bool bold = false, int lines = 1, int width = ContentWidth)
    {
        var label = new NSTextField
        {
            StringValue = text, Editable = false, Selectable = false, Bordered = false, Bezeled = false,
            DrawsBackground = false, Font = MacControls.Font(size, bold), TextColor = NSColor.Label,
            UsesSingleLineMode = lines == 1, MaximumNumberOfLines = lines,
            LineBreakMode = lines == 1 ? NSLineBreakMode.TruncatingTail : NSLineBreakMode.ByWordWrapping,
            PreferredMaxLayoutWidth = width, TranslatesAutoresizingMaskIntoConstraints = false
        };
        label.WidthAnchor.ConstraintEqualTo(width).Active = true;
        if (lines > 1)
        {
            // Fixed height: changing feedback/caption text must not resize the open popover.
            nfloat lineHeight = (nfloat)Math.Ceiling(label.Font!.BoundingRectForFont.Height);
            label.HeightAnchor.ConstraintEqualTo(lineHeight * lines).Active = true;
        }
        return label;
    }

    private static NSButton PushButton(string title, Action action)
    {
        var button = new NSButton { Title = title, BezelStyle = NSBezelStyle.Rounded };
        button.WidthAnchor.ConstraintEqualTo(110).Active = true;
        button.Activated += (_, _) => action();
        return button;
    }

    private static NSButton Checkbox(string title, Action action)
    {
        var button = new NSButton { Title = title, Font = MacControls.Font(12) };
        button.SetButtonType(NSButtonType.Switch);
        button.Activated += (_, _) => action();
        return button;
    }

    private static void SetText(NSTextField field, string text)
    {
        if (field.StringValue != text) field.StringValue = text;
    }

    private static void SetColor(NSTextField field, NSColor color)
    {
        if (!field.TextColor!.Equals(color)) field.TextColor = color;
    }

    private static void SetTip(NSView view, string tip)
    {
        if (view.ToolTip != tip) view.ToolTip = tip;
    }

    // The shared Provider detail of a card or quota box: shown as a fixed-width tip (MacDetailTip) and given to
    // VoiceOver as the help text that the system tooltip used to supply. Written only when it changes.
    private static void SetDetail(CardView view, string detail)
    {
        view.Detail = detail;
        SetHelp(view, detail);
    }

    private static void SetHelp(NSView view, string help)
    {
        if (view.AccessibilityHelp != help) view.AccessibilityHelp = help;
    }

    // The row's accessibility label (what VoiceOver reads); assigned only when it changes, because
    // reassigning every tick would interrupt a reading.
    private static void SetSpoken(NSView element, string spoken)
    {
        if (element.AccessibilityLabel != spoken) element.AccessibilityLabel = spoken;
    }

    // Rounded box drawn per appearance. With a press action it is a provider card: the whole card is a
    // click target with a hover tint and pointing-hand cursor; without one it is a read-only quota box.
    private sealed class CardView : NSView
    {
        private readonly Action? press;
        private NSTrackingArea? tracking;
        private bool hovered;
        private string detail = "";

        // The fixed-width detail tip of this card or box (empty: none).
        internal string Detail
        {
            get => detail;
            set
            {
                if (detail == value) return;
                detail = value;
                MacDetailTip.TextChanged(this);
            }
        }

        private MacDetailTip.Link? link;

        // The link the detail tip offers (only the Google AI card, while it shows AI Studio).
        internal MacDetailTip.Link? Link
        {
            get => link;
            set
            {
                if (link == value) return;
                link = value;
                MacDetailTip.TextChanged(this);
            }
        }

        internal CardView(Action? press)
        {
            this.press = press;
            TranslatesAutoresizingMaskIntoConstraints = false;
            if (press is null) return;
            // Primary button only; right-click and control-click open the record menu instead.
            AddGestureRecognizer(new NSClickGestureRecognizer(() =>
            {
                if (!MacApplication.IsContextClick(NSApplication.SharedApplication.CurrentEvent)) press();
            }) { ButtonMask = 1 });
            AccessibilityRole = NSAccessibilityRoles.ButtonRole;
        }

        internal bool IsInteractive => press is not null;

        public override bool AccessibilityPerformPress()
        {
            if (press is null) return false;
            press();
            return true;
        }

        public override void UpdateTrackingAreas()
        {
            base.UpdateTrackingAreas();
            if (tracking is not null) RemoveTrackingArea(tracking);
            tracking = new NSTrackingArea(Bounds, NSTrackingAreaOptions.MouseEnteredAndExited |
                NSTrackingAreaOptions.ActiveAlways | NSTrackingAreaOptions.InVisibleRect, this, null);
            AddTrackingArea(tracking);
        }

        public override void MouseEntered(NSEvent theEvent)
        {
            SetHovered(true);
            if (detail.Length > 0) MacDetailTip.Arm(this, () => detail, () => link);
        }

        public override void MouseExited(NSEvent theEvent)
        {
            SetHovered(false);
            MacDetailTip.Cancel(this);
        }

        private void SetHovered(bool value)
        {
            if (press is null || hovered == value) return;
            hovered = value;
            NeedsDisplay = true;
        }

        public override void ResetCursorRects()
        {
            if (press is not null) AddCursorRect(Bounds, NSCursor.PointingHandCursor);
        }

        public override void DrawRect(CGRect dirtyRect)
        {
            // Opaque panel background (or the hover tint); a separator outline marks the box.
            NSBezierPath path = NSBezierPath.FromRoundedRect(Bounds.Inset(0.5f, 0.5f), 8, 8);
            (hovered ? MacControls.CardHoverBackground() : MacControls.PanelBackground).SetFill();
            path.Fill();
            NSColor.Separator.SetStroke();
            path.LineWidth = 1;
            path.Stroke();
        }
    }

    // Drawn per appearance, so it follows light/dark mode.
    private sealed class BackgroundView : NSView
    {
        public override void DrawRect(CGRect dirtyRect)
        {
            MacControls.PanelBackground.SetFill();
            NSGraphics.RectFill(dirtyRect);
        }
    }

    // Top-aligned scroll content.
    private sealed class FlippedView : NSView
    {
        public override bool IsFlipped => true;
    }

    // Read-only usage bar under a quota row. Layers, back to front: track, a faint provider tint up to
    // the snapshot's elapsed-time position (only when the shared model provides one), the used fill and
    // a 1pt time marker that is always on top. For VoiceOver the bar is the row's single element: it is
    // labelled with the row text followed by the comparison (see SpokenRow) while the row's text field
    // is hidden from accessibility, so the row is announced once rather than as label + value.
    internal sealed class UsageBarView : NSView
    {
        internal const int BarHeight = 5;
        internal const double MarkerThickness = 1;
        private readonly nfloat width;

        internal UsageBarView(nfloat width)
        {
            this.width = width;
            TranslatesAutoresizingMaskIntoConstraints = false;
            WidthAnchor.ConstraintEqualTo(width).Active = true;
            HeightAnchor.ConstraintEqualTo(BarHeight).Active = true;
            AccessibilityElement = true;
            AccessibilityRole = NSAccessibilityRoles.LevelIndicatorRole;
        }

        internal double Fraction { get; private set; }
        // null: no comparison for this row (previous, elapsed, unavailable); the bar keeps its plain look.
        internal double? ElapsedPercent { get; private set; }
        internal NSColor FillColor { get; private set; } = NSColor.SecondaryLabel;

        // 0% is empty and 100% is full; any other value keeps a visible fill of at least 2pt.
        internal nfloat FilledWidth => Fraction <= 0 ? 0 : Fraction >= 1 ? width
            : (nfloat)Math.Min(width, Math.Max(2, Math.Round(width * Fraction)));

        internal nfloat ElapsedWidth => ElapsedPercent is { } elapsed
            ? (nfloat)Math.Min(width, Math.Round(width * elapsed / 100, MidpointRounding.AwayFromZero)) : 0;

        // The marker is centered on the elapsed position and kept inside the bar at 0% and 100%.
        internal nfloat MarkerWidth => ElapsedPercent is null ? 0 : (nfloat)MarkerThickness;
        internal nfloat MarkerLeft => ElapsedPercent is null ? 0
            : (nfloat)Math.Clamp(ElapsedWidth - MarkerThickness / 2, 0, width - MarkerThickness);

        internal void Set(double usedPercent, double? elapsedPercent, NSColor color)
        {
            double fraction = double.IsFinite(usedPercent) ? Math.Clamp(usedPercent, 0, 100) / 100 : 0;
            double? elapsed = elapsedPercent is { } value && double.IsFinite(value) && value is >= 0 and <= 100 ? value : null;
            if (fraction == Fraction && elapsed == ElapsedPercent && FillColor.Equals(color)) return;
            Fraction = fraction;
            ElapsedPercent = elapsed;
            FillColor = color;
            NeedsDisplay = true;
        }

        public override void DrawRect(CGRect dirtyRect)
        {
            bool dark = MacControls.IsDark(EffectiveAppearance);
            MacControls.BarPalette palette = MacControls.BarPaletteFor(FillColor, dark);
            nfloat radius = Bounds.Height / 2;
            NSBezierPath track = NSBezierPath.FromRoundedRect(Bounds, radius, radius);
            palette.Track.ToColor().SetFill();
            track.Fill();
            NSGraphicsContext.GlobalSaveGraphicsState();
            track.AddClip();
            // Tint only when a mixture meets the contrast targets; otherwise the marker and text carry it.
            if (ElapsedPercent is not null && palette.HasDistinctTint && ElapsedWidth > 0)
            {
                palette.Elapsed.ToColor().SetFill();
                NSGraphics.RectFill(new CGRect(0, 0, ElapsedWidth, Bounds.Height));
            }
            if (FilledWidth > 0)
            {
                palette.Used.ToColor().SetFill();
                NSGraphics.RectFill(new CGRect(0, 0, FilledWidth, Bounds.Height));
            }
            if (ElapsedPercent is not null)
            {
                if (palette.Halo is { } halo)
                {
                    halo.ToColor().SetFill();
                    nfloat left = (nfloat)Math.Max(0, MarkerLeft - 1);
                    nfloat right = (nfloat)Math.Min(width, MarkerLeft + MarkerWidth + 1);
                    NSGraphics.RectFill(new CGRect(left, 0, right - left, Bounds.Height));
                }
                palette.Marker.ToColor().SetFill();
                NSGraphics.RectFill(new CGRect(MarkerLeft, 0, MarkerWidth, Bounds.Height));
            }
            NSGraphicsContext.GlobalRestoreGraphicsState();
        }
    }

    // One quota row. The value (usage, previous mark, reset) keeps its full width, measured in the real 11pt
    // font first; only the name is shortened, in the middle, with the shared DisplayFormatting.MiddleEllipsis
    // and the same font measure. A row without a split (a waiting or failed row) is one tail-truncated text.
    internal sealed class QuotaRowView : NSView
    {
        private const double NameValueGap = 6;
        private readonly NSTextField name = RowText();
        private readonly NSTextField value = RowText();
        private readonly NSTextField scratch = RowText();
        private readonly NSLayoutConstraint nameWidth;
        private readonly NSLayoutConstraint valueWidth;
        private readonly double width;
        private string? shownName;
        private string? shownValue;

        internal string FullText { get; private set; } = "";
        internal bool Split { get; private set; }
        internal bool ValueFits { get; private set; } = true;
        internal string VisibleName => name.StringValue;
        // Smoke: the painted text of an unsplit row (the Gemini notice) is shown whole on its one line, not tail-truncated.
        internal bool TextFits => !Split && !name.Hidden && Measure(name.StringValue) <= (double)nameWidth.Constant + 0.01;
        internal string VisibleValue => value.Hidden ? "" : value.StringValue;
        internal double NameWidth => nameWidth.Constant;
        internal double ValueWidth => valueWidth.Constant;
        internal bool HasAccessibilityLabel => !string.IsNullOrEmpty(AccessibilityLabel) ||
            !string.IsNullOrEmpty(name.AccessibilityLabel) || !string.IsNullOrEmpty(value.AccessibilityLabel);
        internal bool IsAccessibilityElement => AccessibilityElement || name.AccessibilityElement || value.AccessibilityElement;

        private static NSTextField RowText() => new()
        {
            StringValue = "", Editable = false, Selectable = false, Bordered = false, Bezeled = false,
            DrawsBackground = false, Font = MacControls.Font(11, false), TextColor = NSColor.Label,
            UsesSingleLineMode = true, MaximumNumberOfLines = 1, LineBreakMode = NSLineBreakMode.Clipping,
            TranslatesAutoresizingMaskIntoConstraints = false
        };

        internal QuotaRowView(double width)
        {
            this.width = width;
            TranslatesAutoresizingMaskIntoConstraints = false;
            value.Alignment = NSTextAlignment.Right;
            value.LineBreakMode = NSLineBreakMode.TruncatingTail;
            AddSubview(name);
            AddSubview(value);
            nameWidth = name.WidthAnchor.ConstraintEqualTo((nfloat)width);
            valueWidth = value.WidthAnchor.ConstraintEqualTo(0);
            scratch.StringValue = "Ag가";
            // Same height a plain one-line label of this font has, so the popover height is unchanged.
            nfloat height = (nfloat)Math.Ceiling(scratch.IntrinsicContentSize.Height);
            NSLayoutConstraint.ActivateConstraints([
                WidthAnchor.ConstraintEqualTo((nfloat)width), HeightAnchor.ConstraintEqualTo(height),
                name.LeadingAnchor.ConstraintEqualTo(LeadingAnchor), name.TopAnchor.ConstraintEqualTo(TopAnchor),
                name.BottomAnchor.ConstraintEqualTo(BottomAnchor), nameWidth,
                value.TrailingAnchor.ConstraintEqualTo(TrailingAnchor), value.TopAnchor.ConstraintEqualTo(TopAnchor),
                value.BottomAnchor.ConstraintEqualTo(BottomAnchor), valueWidth]);
        }

        // The real width of a candidate text in this row's font (what AppKit lays out for one line).
        private double Measure(string text)
        {
            scratch.StringValue = text;
            return (double)scratch.IntrinsicContentSize.Width;
        }

        internal void HideFromAccessibility()
        {
            name.AccessibilityElement = false;
            value.AccessibilityElement = false;
        }

        internal void Apply(QuotaLine line, NSColor color) => Apply(line.Text, line.NameText, line.ValueText, color);

        internal void Apply(string fullText, string? nameText, string? valueText, NSColor color)
        {
            FullText = fullText;
            if (nameText is not null && valueText is not null)
            {
                // Text unchanged: keep the layout, reassigning it every tick would only cost time.
                if (!Split || nameText != shownName || valueText != shownValue)
                {
                    Split = true;
                    shownName = nameText;
                    shownValue = valueText;
                    double wanted = Math.Ceiling(Measure(valueText));
                    ValueFits = wanted <= width;
                    value.Hidden = false;
                    if (value.StringValue != valueText) value.StringValue = valueText;
                    valueWidth.Constant = (nfloat)Math.Min(width, wanted);
                    double room = Math.Max(0, width - valueWidth.Constant - NameValueGap);
                    string visible = DisplayFormatting.MiddleEllipsis(nameText, room, Measure);
                    name.LineBreakMode = NSLineBreakMode.Clipping;
                    if (name.StringValue != visible) name.StringValue = visible;
                    nameWidth.Constant = (nfloat)room;
                    name.Hidden = room <= 0 || visible.Length == 0;
                }
            }
            else if (Split || shownName is null)
            {
                Split = false;
                shownName = shownValue = null;
                ValueFits = true;
                value.Hidden = true;
                value.StringValue = "";
                valueWidth.Constant = 0;
                nameWidth.Constant = (nfloat)width;
                name.Hidden = false;
                name.LineBreakMode = NSLineBreakMode.TruncatingTail;
            }
            if (!Split && name.StringValue != fullText) name.StringValue = fullText;
            if (!name.TextColor!.Equals(color)) name.TextColor = color;
            if (!value.TextColor!.Equals(color)) value.TextColor = color;
        }

        // Smoke: the painted row is exactly the shared split, the value is whole and the name fits its room.
        internal void VerifyAgainst(QuotaLine row, string owner)
        {
            void Fail(string reason) => throw new InvalidOperationException($"{owner} quota row '{row.WindowId}': {reason}");
            if (Split != (row.NameText is not null && row.ValueText is not null)) Fail("split state differs from the shared model.");
            if (!Split)
            {
                if (name.StringValue != row.Text || !value.Hidden) Fail("an unsplit row must show the plain shared text only.");
                return;
            }
            if (value.StringValue != row.ValueText || value.Hidden) Fail("the value is not shown as the shared value text.");
            double wanted = Math.Ceiling(Measure(row.ValueText!));
            if (wanted <= width && Math.Abs(ValueWidth - wanted) > 0.01) Fail("the value did not get its full measured width.");
            if (ValueFits != (wanted <= width)) Fail("the value fit flag is wrong.");
            double room = Math.Max(0, width - ValueWidth - NameValueGap);
            string expected = DisplayFormatting.MiddleEllipsis(row.NameText!, room, Measure);
            if (name.StringValue != expected || Math.Abs(NameWidth - room) > 0.01) Fail("the name is not the shared middle ellipsis of the room left by the value.");
            if (!name.Hidden && Measure(name.StringValue) > NameWidth + 0.01) Fail("the shown name is wider than its room.");
            if (name.StringValue.Length > 0 && name.StringValue != row.NameText && !name.StringValue.Contains('…') && !name.Hidden)
                Fail("a shortened name must show the ellipsis.");
            if (ValueWidth + NameValueGap + NameWidth > width + 0.01 && NameWidth > 0) Fail("name, gap and value are wider than the row.");
            if (Math.Abs(Frame.Width - width) > 0.5) Fail("the row is not as wide as the box text area.");
        }
    }

    // What VoiceOver reads for a quota row: the shared reading text once (the whole row text, and the
    // comparison with its age when there is one). It is never rebuilt from the visible, shortened name
    // and never gets the comparison appended again.
    internal static string SpokenRow(QuotaLine row) => row.ReadingText ?? row.Text;

    // ---- Native smoke checks (no user data, network or settings) ----

    internal sealed record Layout(CGSize Size, nfloat TitleX, nfloat BoxTextX, nfloat UsableHeight, nfloat BoxTextWidth);

    internal Layout Verify(ScheduleSnapshot snapshot, IReadOnlyList<ProviderStatus> states, IReadOnlyList<QuotaState> quotaStates,
        IReadOnlyDictionary<QuotaProvider, QuotaEarlyResetAlert>? recentEarlyResets = null)
    {
        content.LayoutSubtreeIfNeeded();
        var schedule = StatusPanelModel.Schedule(snapshot);
        if (state.StringValue != schedule.State || countdown.StringValue != schedule.Countdown ||
            next.StringValue != schedule.Next || next.ToolTip != schedule.NextDetail || timeZone.StringValue != schedule.TimeZone)
            throw new InvalidOperationException("Schedule lines differ from the shared panel model.");
        if (cards.Count != 4 || !cards.Keys.SequenceEqual(Enum.GetValues<ProviderKind>()))
            throw new InvalidOperationException("The popover must show four provider cards (ChatGPT, Claude, Google AI, xAI).");
        foreach (ProviderCardText text in StatusPanelModel.Cards(states, snapshot.State))
        {
            Card card = cards[text.Provider];
            if (card.Heading.StringValue != text.Heading || card.Official.StringValue != text.Official ||
                card.Reason.StringValue != text.Reason || card.View.Detail != text.Detail || card.View.ToolTip is not null ||
                card.Heading.ToolTip is not null || card.Official.ToolTip is not null || card.Reason.ToolTip is not null ||
                card.View.AccessibilityLabel != text.Heading)
                throw new InvalidOperationException($"{text.Provider} card differs from the shared panel model.");
            string[] titles = card.Menu.Items.Select(item => item.IsSeparatorItem ? "-" : item.Title).ToArray();
            string[] expected = UsageMeasurementFactory.MenuItems.Select(item => item?.Text ?? "-").ToArray();
            if (!titles.SequenceEqual(expected) || card.Heading.Menu != card.Menu || card.Reason.Menu != card.Menu)
                throw new InvalidOperationException($"{text.Provider} record menu differs from the shared item list.");
            // The whole card is the click target: one primary-button recognizer, exposed as a button.
            if (!card.View.IsInteractive || card.View.GestureRecognizers is not [NSClickGestureRecognizer { ButtonMask: 1 }] ||
                card.View.AccessibilityRole != NSAccessibilityRoles.ButtonRole.ToString())
                throw new InvalidOperationException($"{text.Provider} card is not a whole-card click target.");
            // The heading is never cut off.
            if (card.Heading.AttributedStringValue.Size.Width > card.Heading.Frame.Width + 0.5)
                throw new InvalidOperationException($"{text.Provider} card heading is truncated.");
        }
        // All four cards share one geometry: xAI (the last card) has no heading exception, so its heading is as wide and its card as
        // tall as the other three, and the cards are stacked with the same gap.
        Card[] ordered = [.. Enum.GetValues<ProviderKind>().Select(provider => cards[provider])];
        if (ordered.Select(card => Math.Round(card.Heading.Frame.Width, 1)).Distinct().Count() != 1 ||
            ordered.Select(card => Math.Round(card.View.Frame.Width, 1)).Distinct().Count() != 1 ||
            ordered.Select(card => Math.Round(card.View.Frame.Height, 1)).Distinct().Count() != 1)
            throw new InvalidOperationException("The four provider cards differ in heading width, card width or card height.");
        double[] gaps = [.. ordered.Zip(ordered.Skip(1), (upper, lower) => Math.Round(Math.Abs(upper.View.Frame.Y - lower.View.Frame.Y) - upper.View.Frame.Height, 1))];
        if (gaps.Distinct().Count() != 1)
            throw new InvalidOperationException($"The provider cards are not evenly spaced ({string.Join(", ", gaps)}pt).");
        if (cards[ProviderKind.OpenAI].Heading.StringValue.Split(' ')[0] != "ChatGPT")
            throw new InvalidOperationException("The OpenAI card does not show the ChatGPT product name.");
        // The official status of ProviderKind.Gemini is shown as Google AI (#223); the quota boxes keep their own names.
        Card google = cards[ProviderKind.Gemini];
        if (!google.Heading.StringValue.StartsWith("Google AI   ", StringComparison.Ordinal) ||
            !google.View.Detail.Contains("\n대상: Google 공식 대시보드의 Gemini 제품 기준 · Gemini 앱·Antigravity 공통 · Gemini Notebook·기타 제품 제외\n", StringComparison.Ordinal))
            throw new InvalidOperationException("The Gemini status card does not show the Google AI name and its scope line.");
        var sections = QuotaPanelModel.Sections(quotaStates, snapshot.NowUtc, recentEarlyResets);
        if (quotas.Count != sections.Count)
            throw new InvalidOperationException("Quota sections differ from the shared panel model.");
        if (!quotaStack.ArrangedSubviews.SequenceEqual(sections.Select(section => (NSView)quotas[section.Provider].Box)))
            throw new InvalidOperationException("Quota boxes are not stacked in the shared section order.");
        foreach (QuotaSectionText section in sections)
        {
            QuotaViews views = quotas[section.Provider];
            if (views.Heading.StringValue != section.Heading.Text || views.Metadata.StringValue != section.Metadata.Text ||
                views.Rows.Count != section.Rows.Count || (views.Scope?.StringValue ?? "") != (section.Scope?.Text ?? "") ||
                section.Rows.Any(row => views.Rows[row.WindowId].FullText != row.Text))
                throw new InvalidOperationException($"{section.Provider} quota lines differ from the shared panel model.");
            // VoiceOver: one element per row. A row with a bar is spoken by the bar (row text, then the
            // shared comparison; no comparison, no suffix) and its text field is hidden, so the visible
            // text is never announced twice; a row without a bar keeps its plain text field untouched.
            foreach (QuotaLine row in section.Rows)
            {
                QuotaRowView field = views.Rows[row.WindowId];
                bool hasSpokenBar = views.Bars.TryGetValue(row.WindowId, out UsageBarView? spokenBar);
                if (hasSpokenBar != spokenByBar.Contains(field) || field.HasAccessibilityLabel)
                    throw new InvalidOperationException($"{section.Provider} row '{row.WindowId}' text field accessibility is inconsistent " +
                        $"(hidden {spokenByBar.Contains(field)}, bar {hasSpokenBar}, label set {field.HasAccessibilityLabel}).");
                if (hasSpokenBar && (field.IsAccessibilityElement || spokenBar!.AccessibilityLabel != SpokenRow(row)))
                    throw new InvalidOperationException($"{section.Provider} row {row.WindowId} is not spoken once as the shared reading text.");
                field.VerifyAgainst(row, section.Provider.ToString());
            }
            // One Provider detail per box: the box carries the shared text as its fixed-width tip (its tracking area covers
            // every line and bar), no line or bar has a system tooltip of its own, and VoiceOver help on the box and the bars is the same text.
            NSView[] lines = new NSView?[] { views.Heading, views.Scope, views.Metadata }
                .OfType<NSView>().Concat(views.Rows.Values).Concat(views.Bars.Values).ToArray();
            if (section.Detail.Length == 0 || views.Box.Detail != section.Detail || views.Box.ToolTip is not null ||
                lines.Any(view => view.ToolTip is not null) ||
                views.Box.AccessibilityHelp != section.Detail || views.Bars.Values.Any(bar => bar.AccessibilityHelp != section.Detail))
                throw new InvalidOperationException($"{section.Provider} quota box does not show the single shared Provider detail.");
            // A usage bar per row with a value (none for a waiting or failed row), drawn from the model's
            // used percentage; previous/elapsed (Muted) values use the muted color, never the provider color.
            foreach (QuotaLine row in section.Rows)
            {
                bool hasBar = views.Bars.TryGetValue(row.WindowId, out UsageBarView? bar);
                if (row.UsedPercent is not { } used)
                {
                    if (hasBar) throw new InvalidOperationException($"{section.Provider} row without a value has a usage bar.");
                    continue;
                }
                NSColor expectedColor = row.Tone == PanelTone.Muted ? MacControls.QuotaBarPreviousColor(section.Provider)
                    : MacControls.QuotaBarColor(section.Provider);
                if (!hasBar || Math.Abs(bar!.Fraction - Math.Clamp(used, 0, 100) / 100) > 1e-9 ||
                    !bar.FillColor.Equals(expectedColor) || bar.GestureRecognizers.Length != 0 || bar.Menu is not null ||
                    !bar.AccessibilityElement)
                    throw new InvalidOperationException($"{section.Provider} usage bar for {row.WindowId} is wrong.");
                // Time layer: the shared model's elapsed percentage, hidden (plain bar, no marker) whenever
                // the row has no comparison or is shown muted (previous / reset elapsed).
                double? expectedElapsed = row.Tone == PanelTone.Muted ? null : row.ElapsedPercent;
                if (bar.ElapsedPercent != expectedElapsed)
                    throw new InvalidOperationException($"{section.Provider} {row.WindowId} bar elapsed {bar.ElapsedPercent} != {expectedElapsed}.");
                if (expectedElapsed is null)
                {
                    if (bar.ElapsedWidth != 0 || bar.MarkerWidth != 0 || row.ComparisonText is not null && row.Tone != PanelTone.Muted)
                        throw new InvalidOperationException($"{section.Provider} {row.WindowId} draws a time layer without a comparison.");
                }
                else
                {
                    nfloat barWidth = bar.Frame.Width;
                    nfloat expectedWidth = (nfloat)Math.Round(barWidth * expectedElapsed.Value / 100, MidpointRounding.AwayFromZero);
                    nfloat expectedLeft = (nfloat)Math.Clamp(expectedWidth - UsageBarView.MarkerThickness / 2, 0,
                        barWidth - UsageBarView.MarkerThickness);
                    if (Math.Abs(bar.ElapsedWidth - expectedWidth) > 0.01 || Math.Abs(bar.MarkerLeft - expectedLeft) > 0.01 ||
                        bar.MarkerWidth != UsageBarView.MarkerThickness || bar.MarkerLeft < 0 ||
                        bar.MarkerLeft + bar.MarkerWidth > barWidth + 0.01)
                        throw new InvalidOperationException($"{section.Provider} {row.WindowId} time marker is misplaced.");
                    if (expectedElapsed.Value <= 0 && bar.MarkerLeft != 0 ||
                        expectedElapsed.Value >= 100 && Math.Abs(bar.MarkerLeft + bar.MarkerWidth - barWidth) > 0.01)
                        throw new InvalidOperationException($"{section.Provider} {row.WindowId} marker is not kept inside at the end points.");
                }
                // 0% is empty, 100% is full, anything between shows a visible fill.
                nfloat filled = bar.FilledWidth;
                bool ok = used <= 0 ? filled == 0 : used >= 100 ? filled == bar.Frame.Width : filled >= 2 && filled <= bar.Frame.Width;
                if (!ok) throw new InvalidOperationException($"{section.Provider} usage bar fill {filled}pt does not match {used}%.");
            }
            // Read-only: no click, hover, cursor or record menu on a quota box.
            if (views.Box.IsInteractive || views.Box.GestureRecognizers.Length != 0 || views.Box.Menu is not null)
                throw new InvalidOperationException($"{section.Provider} quota box must not be clickable.");
        }

        // Alignment rule: titles on the outer edge, every boxed line one CardPadding further in.
        nfloat X(NSView view) => view.ConvertPointToView(CGPoint.Empty, content).X;
        nfloat titleX = X(title);
        if (Math.Abs(X(quotaTitle) - titleX) > 0.5)
            throw new InvalidOperationException($"Quota title x {X(quotaTitle)} differs from the panel title x {titleX}.");
        NSView[] boxed = cards.Values.SelectMany(card => new NSView[] { card.Heading, card.Official, card.Reason })
            .Concat(quotas.Values.SelectMany(q => new NSView?[] { q.Heading, q.Scope, q.Metadata }.OfType<NSView>()).Where(view => !view.Hidden))
            .ToArray();
        // A label's frame sits a couple of points left of where its text starts (its alignment rect), so
        // a bar must start at its row's alignment-rect x, i.e. exactly where that row's text starts, and
        // span the text width. A quota row view starts exactly where its name text starts, so its frame x
        // must equal the heading's text start, and the bar starts there too.
        foreach (QuotaViews q in quotas.Values)
        {
            nfloat headingTextStart = X(q.Heading) + (q.Heading.GetAlignmentRectForFrame(q.Heading.Frame).X - q.Heading.Frame.X);
            foreach (QuotaRowView rowView in q.Rows.Values)
                if (Math.Abs(X(rowView) - headingTextStart) > 0.5)
                    throw new InvalidOperationException($"A quota row starts at x {X(rowView)}, not at the heading text start {headingTextStart}.");
            foreach (var (windowId, bar) in q.Bars)
            {
                QuotaRowView rowField = q.Rows[windowId];
                nfloat textStart = rowField.Frame.X;
                if (Math.Abs(bar.Frame.X - textStart) > 0.5 || Math.Abs(bar.Frame.Width - (ContentWidth - CardPadding * 2)) > 0.5)
                    throw new InvalidOperationException(
                        $"A usage bar does not line up with its row text (bar x {bar.Frame.X}, text x {textStart}, width {bar.Frame.Width}).");
            }
        }
        nfloat boxX = X(cards[ProviderKind.OpenAI].Heading);
        if (boxed.Any(view => Math.Abs(X(view) - boxX) > 0.5) || Math.Abs(boxX - titleX - CardPadding) > 0.5)
            throw new InvalidOperationException("Card and quota box text do not start at the same x: " +
                string.Join(", ", boxed.Select(X).Distinct().Select(x => x.ToString("0.#"))));
        if (Math.Abs(X(cards[ProviderKind.OpenAI].View) - X(quotas.Values.First().Box)) > 0.5)
            throw new InvalidOperationException("Provider cards and quota boxes are not aligned.");

        // With room, the quota area fits its boxes exactly: no scrolling and no gap below them.
        CGSize size = popover.ContentSize;
        nfloat rowsHeight = (nfloat)Math.Ceiling(quotaStack.FittingSize.Height);
        if (rowsHeight <= MaximumQuotaHeight && size.Height < availableHeight &&
            Math.Abs(quotaScroll.Frame.Height - rowsHeight) > 0.5)
            throw new InvalidOperationException($"Quota area {quotaScroll.Frame.Height}pt does not fit its {rowsHeight}pt of boxes.");
        if (size.Width != PanelWidth || size.Height > availableHeight)
            throw new InvalidOperationException($"Popover {size.Width}x{size.Height} does not fit {PanelWidth}x{availableHeight}.");
        NSView[] rows = root.ArrangedSubviews;
        for (int i = 0; i < rows.Length; i++)
        {
            CGRect frame = rows[i].Frame;
            if (frame.Width <= 0 || frame.Height <= 0 || frame.X < 0 || frame.Y < 0 ||
                frame.Right > root.Bounds.Width + 0.5 || frame.Bottom > root.Bounds.Height + 0.5)
                throw new InvalidOperationException("A popover row is outside the visible content.");
            for (int j = i + 1; j < rows.Length; j++)
                if (frame.IntersectsWith(rows[j].Frame))
                    throw new InvalidOperationException("Popover rows overlap.");
        }
        return new(size, titleX, boxX, availableHeight, ContentWidth - CardPadding * 2);
    }

    // Smoke: the size the four provider cards share (xAI is the last one), for the smoke summary.
    internal string CardGeometry()
    {
        Card xai = cards[ProviderKind.Xai];
        return $"{xai.View.Frame.Width:0}x{xai.View.Frame.Height:0}pt, heading {xai.Heading.Frame.Width:0}x{xai.Heading.Frame.Height:0}pt";
    }

    // Smoke: the popover content as a PNG, only to save synthetic review images when a smoke run is asked to.
    internal NSData? SnapshotPng()
    {
        content.LayoutSubtreeIfNeeded();
        NSBitmapImageRep? bitmap = content.BitmapImageRepForCachingDisplayInRect(content.Bounds);
        if (bitmap is null) return null;
        content.CacheDisplay(content.Bounds, bitmap);
        return bitmap.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png, new NSDictionary());
    }

    // Smoke: for the layout last fitted, scroll the panel the way a user would and report the first control that cannot be
    // brought fully into view (null when every card, the quota area and the controls can).
    internal (nfloat Document, nfloat Visible, bool Scrolls, string? Unreachable) ScrollAudit()
    {
        NSClipView clip = SettledClip();
        nfloat document = page.Frame.Height, visible = clip.Bounds.Height;
        if (Math.Abs(visible - popover.ContentSize.Height) > 0.5)
            return (document, visible, document > visible + 0.5, $"popover size ({popover.ContentSize.Height}pt) not applied to the scroll view ({visible}pt)");
        nfloat maximum = (nfloat)Math.Max(0, document - visible);
        var targets = new List<(string Name, NSView View)> { ("title", title) };
        foreach (var (provider, card) in cards) targets.Add((provider + " card", card.View));
        targets.AddRange([("quota title", quotaTitle), ("quota area", quotaScroll), ("check times", checkedCaption)]);
        foreach (CreditViews credit in credits) targets.Add((credit.Provider + " credit box", credit.Box));
        targets.AddRange([("Refresh", refresh), ("feedback", feedback), ("holiday option", holiday), ("auto start option", autoStart)]);
        string? unreachable = null;
        foreach (var (name, view) in targets)
        {
            CGRect inPage = view.ConvertRectToView(view.Bounds, page);
            clip.ScrollToPoint(new CGPoint(0, Math.Clamp(inPage.Y, 0, maximum)));
            pageScroll.ReflectScrolledClipView(clip);
            CGRect seen = view.ConvertRectToView(view.Bounds, clip);
            if (seen.Y < clip.Bounds.Y - 0.5 || seen.Bottom > clip.Bounds.Bottom + 0.5) unreachable ??= name;
        }
        clip.ScrollToPoint(CGPoint.Empty);
        pageScroll.ReflectScrolledClipView(clip);
        return (document, visible, document > visible + 0.5, unreachable);
    }

    // A shown popover may apply a new ContentSize a moment later; give it a few run-loop turns before the scroll view is read.
    private NSClipView SettledClip()
    {
        content.LayoutSubtreeIfNeeded();
        NSClipView clip = pageScroll.ContentView;
        for (int turn = 0; turn < 10 && Math.Abs(clip.Bounds.Height - popover.ContentSize.Height) > 0.5; turn++)
        {
            NSRunLoop.Main.RunUntil(NSRunLoopMode.Default, NSDate.FromTimeIntervalSinceNow(0.05));
            content.LayoutSubtreeIfNeeded();
        }
        return clip;
    }

    // Smoke: scroll the panel to its top or bottom (review pictures of a short screen).
    internal void ScrollPanel(bool toBottom)
    {
        NSClipView clip = SettledClip();
        nfloat maximum = (nfloat)Math.Max(0, page.Frame.Height - clip.Bounds.Height);
        clip.ScrollToPoint(new CGPoint(0, toBottom ? maximum : 0));
        pageScroll.ReflectScrolledClipView(clip);
    }

    // Smoke: scroll the quota area itself (inside the popover) to its top or bottom (review pictures).
    internal void ScrollQuotaArea(bool toBottom)
    {
        content.LayoutSubtreeIfNeeded();
        NSClipView clip = quotaScroll.ContentView;
        nfloat maximum = (nfloat)Math.Max(0, quotaScroll.DocumentView!.Frame.Height - clip.Bounds.Height);
        clip.ScrollToPoint(new CGPoint(0, toBottom ? maximum : 0));
        quotaScroll.ReflectScrolledClipView(clip);
    }

    // Smoke: the quota area is capped, so a box below the cap must be reachable by scrolling it. True when the
    // whole box can be brought inside the visible area; the area is scrolled back to the top afterwards.
    internal bool QuotaBoxScrollsIntoView(QuotaProvider provider)
    {
        content.LayoutSubtreeIfNeeded();
        NSClipView clip = quotaScroll.ContentView;
        NSView document = quotaScroll.DocumentView!;
        NSView box = quotas[provider].Box;
        CGRect inDocument = box.ConvertRectToView(box.Bounds, document);
        nfloat maximum = (nfloat)Math.Max(0, document.Frame.Height - clip.Bounds.Height);
        clip.ScrollToPoint(new CGPoint(0, Math.Clamp(inDocument.Y, 0, maximum)));
        quotaScroll.ReflectScrolledClipView(clip);
        CGRect seen = box.ConvertRectToView(box.Bounds, clip);
        bool visible = seen.Y >= clip.Bounds.Y - 0.5 && seen.Bottom <= clip.Bounds.Bottom + 0.5;
        ScrollQuotaArea(toBottom: false);
        return visible;
    }

    // Smoke: every visible line of a box, down to its last one, can be brought fully into view the way a user would scroll:
    // the quota area first, then the whole panel when it scrolls too. Unlike QuotaBoxScrollsIntoView this also holds when the
    // quota area is shorter than the box. Both scroll views are back at the top afterwards.
    internal bool QuotaBoxLinesReachable(QuotaProvider provider)
    {
        NSClipView panelClip = SettledClip(), areaClip = quotaScroll.ContentView;
        NSView document = quotaScroll.DocumentView!;
        bool reachable = true;
        foreach (NSView line in ((NSStackView)quotas[provider].Heading.Superview!).ArrangedSubviews.Where(view => !view.Hidden))
        {
            ScrollTo(quotaScroll, areaClip, line.ConvertRectToView(line.Bounds, document).Y, document.Frame.Height);
            ScrollTo(pageScroll, panelClip, line.ConvertRectToView(line.Bounds, page).Y, page.Frame.Height);
            reachable &= Inside(line, areaClip) && Inside(line, panelClip);
        }
        ScrollPanel(toBottom: false);
        ScrollQuotaArea(toBottom: false);
        return reachable;

        static void ScrollTo(NSScrollView scroll, NSClipView clip, nfloat y, nfloat documentHeight)
        {
            clip.ScrollToPoint(new CGPoint(0, Math.Clamp(y, 0, (nfloat)Math.Max(0, documentHeight - clip.Bounds.Height))));
            scroll.ReflectScrolledClipView(clip);
        }

        static bool Inside(NSView view, NSClipView clip)
        {
            CGRect seen = view.ConvertRectToView(view.Bounds, clip);
            return seen.Height > 0 && seen.Y >= clip.Bounds.Y - 0.5 && seen.Bottom <= clip.Bounds.Bottom + 0.5;
        }
    }

    // Smoke: draw the popover content under a fixed appearance (review pictures of light and dark); null follows the system.
    // The app appearance is set too: semantic label colors (secondary text) only resolve for the picture when the app has it.
    internal void SetSmokeAppearance(bool? dark)
    {
        NSAppearance? appearance = dark is null ? null
            : NSAppearance.GetAppearance(dark.Value ? NSAppearance.NameDarkAqua : NSAppearance.NameAqua);
        content.Appearance = appearance;
        NSApplication.SharedApplication.Appearance = appearance;
    }

    // Smoke: what a quota bar tells VoiceOver: its name (label), the detail tip hovering it shows (its box's) and the accessibility help.
    internal (string Label, string? Tip, string? Help) QuotaBarAccessibility(QuotaProvider provider, string windowId)
    {
        QuotaViews views = quotas[provider];
        UsageBarView bar = views.Bars[windowId];
        return (bar.AccessibilityLabel ?? "", views.Box.Detail, bar.AccessibilityHelp);
    }

    // Smoke: the fixed-width detail tip text each card and quota box carries.
    internal string CardDetail(ProviderKind provider) => cards[provider].View.Detail;
    internal MacDetailTip.Link? CardLink(ProviderKind provider) => cards[provider].View.Link;
    internal CGRect CardScreenFrame(ProviderKind provider)
    {
        CardView view = cards[provider].View;
        return view.Window!.ConvertRectToScreen(view.ConvertRectToView(view.Bounds, null));
    }
    internal string QuotaDetail(QuotaProvider provider) => quotas[provider].Box.Detail;

    // Smoke: show the real tip (the popover must be shown) for a card or a quota box at a point inside it, and return its frame.
    internal CGRect? ShowDetailTip(ProviderKind? card, QuotaProvider? quota)
    {
        CardView view = card is { } kind ? cards[kind].View : quotas[quota!.Value].Box;
        CGPoint inside = view.Window!.ConvertPointToScreen(view.ConvertPointToView(new CGPoint(view.Bounds.Width / 2, view.Bounds.Height / 2), null));
        MacDetailTip.Present(view, view.Detail, inside, view.Link);
        return MacDetailTip.ShownFrame;
    }

    // Smoke: the visible quota area height (shrinks and scrolls on a short screen).
    internal nfloat QuotaAreaHeight => quotaScroll.Frame.Height;
    internal nfloat QuotaRowsHeight => (nfloat)Math.Ceiling(quotaStack.FittingSize.Height);

    // Smoke: press a card as VoiceOver or a click would.
    internal bool PressCard(ProviderKind provider) => cards[provider].View.AccessibilityPerformPress();

    // The shared row text (name and value together, as before the split), not what is painted.
    internal string QuotaRowText(QuotaProvider provider, string windowId) => quotas[provider].Rows[windowId].FullText;

    // Smoke: what the row paints: the (possibly shortened) name, the value, and how wide each field is.
    internal (string Name, string Value, double NameWidth, double ValueWidth, bool ValueFits) QuotaRowParts(QuotaProvider provider, string windowId)
    {
        QuotaRowView row = quotas[provider].Rows[windowId];
        return (row.VisibleName, row.VisibleValue, row.NameWidth, row.ValueWidth, row.ValueFits);
    }

    // Smoke: whether a box's unsplit row text is shown whole on one line, and whether its metadata line takes no room.
    internal bool QuotaRowTextFits(QuotaProvider provider, string windowId) => quotas[provider].Rows[windowId].TextFits;
    internal bool QuotaMetadataHidden(QuotaProvider provider) => quotas[provider].Metadata.Hidden;
    internal nfloat QuotaBoxHeight(QuotaProvider provider) => quotas[provider].Box.Frame.Height;

    // Smoke: spoken value of a row and the time layer of its bar.
    internal string QuotaRowSpoken(QuotaProvider provider, string windowId) =>
        quotas[provider].Bars.TryGetValue(windowId, out UsageBarView? bar) ? bar.AccessibilityLabel ?? ""
            : quotas[provider].Rows[windowId].FullText;
    internal (double? Elapsed, nfloat MarkerLeft, nfloat MarkerWidth, nfloat ElapsedWidth) QuotaBarTime(QuotaProvider provider, string windowId)
    {
        UsageBarView bar = quotas[provider].Bars[windowId];
        return (bar.ElapsedPercent, bar.MarkerLeft, bar.MarkerWidth, bar.ElapsedWidth);
    }

    // Smoke: how many usage bars are drawn, and the visible fill of one of them.
    internal int QuotaBarCount => quotas.Values.Sum(views => views.Bars.Count);

    // Smoke: what the panel really holds per quota box (its row IDs, the box view, how many boxes), to compare with the model.
    internal string[] QuotaRowIds(QuotaProvider provider) => quotas[provider].Rows.Keys.Order(StringComparer.Ordinal).ToArray();
    internal NSView QuotaBoxView(QuotaProvider provider) => quotas[provider].Box;
    internal int QuotaBoxCount => quotas.Count;
    // Smoke: the lines of one box in stack order (top to bottom): heading, scope, rows by their unsplit text, "(bar)" and
    // metadata; hidden lines left out.
    internal string[] QuotaBoxLines(QuotaProvider provider) =>
        ((NSStackView)quotas[provider].Heading.Superview!).ArrangedSubviews.Where(view => !view.Hidden).Select(view => view switch
        {
            QuotaRowView row => row.FullText,
            NSTextField field => field.StringValue,
            UsageBarView => "(bar)",
            _ => "(other)"
        }).ToArray();
    internal nfloat QuotaBarFill(QuotaProvider provider, string windowId) => quotas[provider].Bars[windowId].FilledWidth;

    public void Dispose()
    {
        Close();
        popover.Dispose();
        foreach (Card card in cards.Values) card.Menu.Dispose();
    }
}
