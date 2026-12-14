using AppKit;
using CoreGraphics;
using Foundation;

namespace AiBurgerClock;

internal sealed partial class MacStatusPanel
{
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

        // Alignment rule: titles on the column outer edge, every boxed line one CardPadding further in.
        nfloat X(NSView view) => view.ConvertPointToView(CGPoint.Empty, content).X;
        nfloat titleX = X(title);
        if (Math.Abs(X(quotaTitle) - titleX) > 0.5)
            throw new InvalidOperationException($"Quota title x {X(quotaTitle)} differs from the panel title x {titleX}.");
        NSView[] quotaBoxed = quotas.Values.SelectMany(q => new NSView?[] { q.Heading, q.Scope, q.Metadata }.OfType<NSView>()).Where(view => !view.Hidden).ToArray();
        NSView[] cardBoxed = cards.Values.SelectMany(card => new NSView[] { card.Heading, card.Official, card.Reason }).ToArray();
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
        nfloat quotaBoxX = X(quotas.Values.First().Heading);
        nfloat cardBoxX = X(cards[ProviderKind.OpenAI].Heading);
        nfloat leftColX = X(quotas.Values.First().Box);
        nfloat rightColX = X(cards[ProviderKind.OpenAI].View);
        if (quotaBoxed.Any(view => Math.Abs(X(view) - quotaBoxX) > 0.5) || Math.Abs(quotaBoxX - titleX - CardPadding) > 0.5)
            throw new InvalidOperationException("Quota box text does not align with the left column: " +
                string.Join(", ", quotaBoxed.Select(X).Distinct().Select(x => x.ToString("0.#"))));
        if (cardBoxed.Any(view => Math.Abs(X(view) - cardBoxX) > 0.5) || Math.Abs(cardBoxX - (quotaBoxX + ContentWidth + ColumnGap)) > 0.5)
            throw new InvalidOperationException("Provider card text does not align with the right column: " +
                string.Join(", ", cardBoxed.Select(X).Distinct().Select(x => x.ToString("0.#"))));
        if (Math.Abs(leftColX - Inset) > 0.5 || Math.Abs(rightColX - (leftColX + ContentWidth + ColumnGap)) > 0.5)
            throw new InvalidOperationException("Two-column boxes are not aligned to their column edges.");

        // With room, the quota area fits its boxes exactly: no scrolling and no gap below them.
        CGSize size = popover.ContentSize;
        nfloat rowsHeight = (nfloat)Math.Ceiling(quotaStack.FittingSize.Height);
        if (rowsHeight <= MaximumQuotaHeight && size.Height < availableHeight &&
            Math.Abs(quotaScroll.Frame.Height - rowsHeight) > 0.5)
            throw new InvalidOperationException($"Quota area {quotaScroll.Frame.Height}pt does not fit its {rowsHeight}pt of boxes.");
        if (size.Width != PanelWidth || size.Height > availableHeight)
            throw new InvalidOperationException($"Popover {size.Width}x{size.Height} does not fit {PanelWidth}x{availableHeight}.");
        static void VerifyStack(NSStackView stack, string name)
        {
            NSView[] items = stack.ArrangedSubviews;
            for (int i = 0; i < items.Length; i++)
            {
                CGRect frame = items[i].GetAlignmentRectForFrame(items[i].Frame);
                if (frame.Width <= 0 || frame.Height <= 0 || frame.X < -0.5 || frame.Y < -0.5 ||
                    frame.Right > stack.Bounds.Width + 0.5 || frame.Bottom > stack.Bounds.Height + 0.5)
                    throw new InvalidOperationException($"A popover {name} item is outside the visible content.");
                for (int j = i + 1; j < items.Length; j++)
                    if (frame.IntersectsWith(items[j].GetAlignmentRectForFrame(items[j].Frame)))
                        throw new InvalidOperationException($"Popover {name} items overlap.");
            }
        }
        if (leftColumn.Frame.IntersectsWith(rightColumn.Frame) ||
            leftColumn.Frame.Right > root.Bounds.Width + 0.5 || rightColumn.Frame.Right > root.Bounds.Width + 0.5 ||
            leftColumn.Frame.Bottom > root.Bounds.Height + 0.5 || rightColumn.Frame.Bottom > root.Bounds.Height + 0.5)
            throw new InvalidOperationException("Two-column stacks overlap or exceed the popover content.");
        VerifyStack(leftColumn, "left-column");
        VerifyStack(rightColumn, "right-column");
        return new(size, titleX, quotaBoxX, availableHeight, ContentWidth - CardPadding * 2);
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
}
