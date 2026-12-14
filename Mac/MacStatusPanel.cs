using AppKit;
using CoreGraphics;
using Foundation;

namespace AiBurgerClock;

// Left-click popover in the Windows panel order: schedule, provider cards, quotas, check times,
// buttons, feedback, options. Text and tones come from the shared panel models; this file only
// lays them out with AppKit and maps tones to system colors.
internal sealed partial class MacStatusPanel : IDisposable
{
    private const int Inset = 14;
    private const int ColumnGap = 12;
    private const int ContentWidth = 352;
    internal const int PanelWidth = Inset * 2 + ContentWidth * 2 + ColumnGap;
    private const int CardPadding = 8;
    // Two-column layout gives the left column room to show all five quota boxes (~474pt) without scrolling.
    internal const int MaximumQuotaHeight = 600;
    // On a short screen the quota area gives up height first, down to about one box. Below that the whole panel
    // scrolls so every card, box and control stays reachable.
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
    private readonly NSView root;
    private readonly NSStackView leftColumn;
    private readonly NSStackView rightColumn;
    private readonly NSLayoutConstraint rootHeight;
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
        root = new FlippedView { TranslatesAutoresizingMaskIntoConstraints = false };
        root.WidthAnchor.ConstraintEqualTo(PanelWidth).Active = true;
        rootHeight = root.HeightAnchor.ConstraintEqualTo(0);
        rootHeight.Active = true;

        leftColumn = Stack(vertical: true, spacing: 3);
        leftColumn.WidthAnchor.ConstraintEqualTo(ContentWidth).Active = true;
        rightColumn = Stack(vertical: true, spacing: 3);
        rightColumn.WidthAnchor.ConstraintEqualTo(ContentWidth).Active = true;
        root.AddSubview(leftColumn);
        root.AddSubview(rightColumn);
        NSLayoutConstraint.ActivateConstraints([
            leftColumn.TopAnchor.ConstraintEqualTo(root.TopAnchor, 12),
            leftColumn.LeadingAnchor.ConstraintEqualTo(root.LeadingAnchor, Inset),
            rightColumn.TopAnchor.ConstraintEqualTo(root.TopAnchor, 12),
            rightColumn.LeadingAnchor.ConstraintEqualTo(leftColumn.TrailingAnchor, ColumnGap),
            rightColumn.TrailingAnchor.ConstraintEqualTo(root.TrailingAnchor, -Inset)]);

        // Left column: schedule header + personal account quotas (all five boxes visible without scrolling).
        // Alignment rule: section titles sit on the column outer edge; items sit in boxes whose text starts
        // CardPadding further in. Provider cards and quota boxes share the same box width and padding.
        title = Add(leftColumn, Line(StatusPanelModel.Title, 11, bold: true));
        title.TextColor = NSColor.SecondaryLabel;
        state = Add(leftColumn, Line("", 22, bold: true));
        countdown = Add(leftColumn, Line("", 15));
        next = Add(leftColumn, Line("", 12));
        timeZone = Add(leftColumn, Line("", 11));
        timeZone.TextColor = NSColor.SecondaryLabel;
        leftColumn.SetCustomSpacing(10, timeZone);

        quotaTitle = Add(leftColumn, Line(QuotaPanelModel.AccessibleName, 13, bold: true));
        leftColumn.SetCustomSpacing(6, quotaTitle);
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
        leftColumn.AddArrangedSubview(quotaScroll);

        // Right column: four official status cards + status check times + API credits (when on) + controls.
        foreach (ProviderKind provider in Enum.GetValues<ProviderKind>())
        {
            var card = CreateCard(provider, openPage, record);
            cards.Add(provider, card);
            rightColumn.AddArrangedSubview(card.View);
            rightColumn.SetCustomSpacing(6, card.View);
        }
        rightColumn.SetCustomSpacing(10, cards[Enum.GetValues<ProviderKind>()[^1]].View);

        checkedCaption = Add(rightColumn, Line(StatusPanelModel.WaitingCaption, 11, lines: 2));
        rightColumn.SetCustomSpacing(8, checkedCaption);
        refresh = PushButton("Refresh", requestRefresh);
        var buttons = Stack(vertical: false, spacing: 8);
        buttons.AddArrangedSubview(refresh);
        buttons.AddArrangedSubview(PushButton("Statistics", showStatistics));
        rightColumn.AddArrangedSubview(buttons);
        rightColumn.SetCustomSpacing(6, buttons);
        feedback = Add(rightColumn, Line(DefaultFeedback, 11, lines: 2));
        feedback.TextColor = NSColor.SecondaryLabel;
        feedback.ToolTip = DefaultFeedback;
        rightColumn.SetCustomSpacing(6, feedback);

        holiday = Add(rightColumn, Checkbox(StatusPanelModel.HolidayOption, () => changeHoliday(holiday!.State == NSCellStateValue.On)));
        holiday.ToolTip = StatusPanelModel.HolidayOptionDetail;
        holiday.Enabled = false;
        autoStart = Add(rightColumn, Checkbox("로그인 시 자동 실행", () => changeAutoStart(autoStart!.State == NSCellStateValue.On)));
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
        nfloat leftHeight = (nfloat)Math.Ceiling(leftColumn.FittingSize.Height) + 24;
        if (leftHeight > availableHeight && quota - (leftHeight - availableHeight) >= MinimumQuotaHeight)
        {
            quotaHeight.Constant = quota - (leftHeight - availableHeight);
            content.LayoutSubtreeIfNeeded();
            leftHeight = (nfloat)Math.Ceiling(leftColumn.FittingSize.Height) + 24;
        }
        nfloat rightHeight = (nfloat)Math.Ceiling(rightColumn.FittingSize.Height) + 24;
        nfloat height = (nfloat)Math.Max(leftHeight, rightHeight);
        rootHeight.Constant = height;
        content.LayoutSubtreeIfNeeded();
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
                rightColumn.RemoveView(creditSection);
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
                rightColumn.InsertArrangedSubview(creditSection, Array.IndexOf(rightColumn.ArrangedSubviews, checkedCaption) + 1);
                rightColumn.SetCustomSpacing(8, creditSection);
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
        Array.IndexOf(rightColumn.ArrangedSubviews, creditSection) > Array.IndexOf(rightColumn.ArrangedSubviews, checkedCaption);

    internal nfloat CreditSectionHeight => creditSection is null ? 0 : (nfloat)Math.Ceiling(creditSection.FittingSize.Height);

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

    private static T Add<T>(NSStackView column, T view) where T : NSView
    {
        column.AddArrangedSubview(view);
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

    public void Dispose()
    {
        Close();
        popover.Dispose();
        foreach (Card card in cards.Values) card.Menu.Dispose();
    }
}
