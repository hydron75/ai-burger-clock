using System.Text.RegularExpressions;
namespace AiBurgerClock;

// Uses the existing popup's middle area; extra model-scoped windows can scroll.
internal sealed partial class AccountQuotaView : Panel, IMessageFilter
{
    [GeneratedRegex(@"\s+|\S+")]
    private static partial Regex WrapTokenRegex();

    private readonly QuotaDetailPopup details = new();
    private readonly System.Windows.Forms.Timer detailDelay = new() { Interval = SystemInformation.MouseHoverTime };
    private readonly System.Windows.Forms.Timer detailLifetime = new() { Interval = 10000 };
    private readonly System.Windows.Forms.Timer detailLeaveDelay = new() { Interval = SystemInformation.MouseHoverTime };
    private readonly System.Windows.Forms.Timer detailPointerMonitor = new() { Interval = 100 };
    internal const int DetailWidth = 320; // Whole tooltip width at 96 DPI, including padding.
    private const int DetailPadding = 8;
    private readonly Font headingFont = new("Segoe UI", 9F, FontStyle.Bold);
    private readonly Font rowFont = new("Segoe UI", 8.5F);
    private readonly Font metaFont = new("Segoe UI", 8F);
    private readonly Dictionary<QuotaProvider, Label> headings = new();
    private readonly Dictionary<QuotaProvider, Label> scopes = new();
    private readonly Dictionary<QuotaProvider, Label> metadata = new();
    private readonly Dictionary<(QuotaProvider, string), Label> rows = new();
    private readonly Dictionary<(QuotaProvider, string), QuotaBalanceBar> bars = new();
    private readonly Dictionary<Control, QuotaProvider> detailOwners = new();
    private readonly Dictionary<QuotaProvider, string> providerDetails = new();
    private readonly Func<Point> pointerPosition;
    private QuotaProvider? pendingDetail;
    private QuotaProvider? dismissedDetail;
    private Form? detailOwner;
    private bool filteringDetailInput;
    private string layoutKey = "";
    private bool sizingBoxes;
    private sealed record CreditControls(Label Summary, List<(Label, QuotaBalanceBar)> Lines, Label? Overflow);
    private readonly List<CreditControls> creditRows = new();
    private readonly ToolTip creditTip = new() { AutoPopDelay = 20000 };

    public AccountQuotaView() : this(() => Cursor.Position) { }

    // A synthetic pointer lets smoke exercise real hover/timer delivery without moving the user's mouse.
    internal AccountQuotaView(Func<Point> pointerPosition)
    {
        this.pointerPosition = pointerPosition;
        Name = "AccountQuotaView";
        AutoScroll = true;
        BackColor = Color.FromArgb(248, 249, 250);
        AccessibleName = QuotaPanelModel.AccessibleName;
        detailDelay.Tick += (_, _) =>
        {
            detailDelay.Stop();
            if (pendingDetail is { } provider && ProviderAt(pointerPosition()) == provider)
                ShowDetail(provider, pointerPosition());
            else HideDetail();
        };
        detailPointerMonitor.Tick += (_, _) => CheckDetailPointer(pointerPosition());
        detailLifetime.Tick += (_, _) => DismissDetail();
        detailLeaveDelay.Tick += (_, _) => FinishDetailLeave(pointerPosition());
        details.MouseLeave += (_, _) => DeferDetailLeave();
        details.MouseEnter += (_, _) => detailLeaveDelay.Stop();
        VisibleChanged += (_, _) => { if (!Visible) { dismissedDetail = null; HideDetail(); } };
        Scroll += (_, _) => HideDetail();
    }

    internal QuotaDetailPopup Details => details;
    internal string DetailFor(Control control) => detailOwners.TryGetValue(control, out var provider)
        ? providerDetails.GetValueOrDefault(provider, "") : "";
    internal static readonly Font DetailFont = SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont;

    internal static Size MeasureDetail(Graphics graphics, string text, int dpi, int workingAreaWidth, int? contentWidth = null) =>
        MeasureDetail(graphics, text, dpi, workingAreaWidth, out _, contentWidth);

    internal static Size MeasureDetail(Graphics graphics, string text, int dpi, int workingAreaWidth,
        out IReadOnlyList<string> lines, int? contentWidth = null)
    {
        int padding = ScaleDetail(DetailPadding, dpi);
        int width = Math.Min(ScaleDetail(DetailWidth, dpi), Math.Max(2 * padding + 1, workingAreaWidth - 2 * padding));
        width = Math.Min(width, contentWidth ?? width);
        lines = DetailLines(graphics, text, width - 2 * padding);
        return new Size(width, (int)Math.Ceiling(lines.Count * DetailFont.GetHeight(graphics)) + 2 * padding);
    }

    internal static void DrawDetail(Graphics graphics, Rectangle bounds, string text, int dpi)
    {
        int width = bounds.Width - 2 * ScaleDetail(DetailPadding, dpi);
        DrawDetail(graphics, bounds, DetailLines(graphics, text, width), dpi, bounds);
    }

    internal static void DrawDetail(Graphics graphics, Rectangle bounds, IReadOnlyList<string> lines, int dpi,
        Rectangle frame)
    {
        graphics.Clear(Color.White);
        int padding = ScaleDetail(DetailPadding, dpi);
        var content = Rectangle.Inflate(bounds, -padding, -padding);
        using var format = DetailFormat();
        format.FormatFlags |= StringFormatFlags.NoWrap;
        var state = graphics.Save();
        try
        {
            graphics.SetClip(content, System.Drawing.Drawing2D.CombineMode.Intersect);
            float y = content.Y, height = DetailFont.GetHeight(graphics);
            var clip = graphics.VisibleClipBounds;
            foreach (string line in lines)
            {
                if (y >= clip.Bottom) break;
                if (y + height > clip.Top)
                    graphics.DrawString(line, DetailFont, Brushes.Black, new PointF(content.X, y), format);
                y += height;
            }
        }
        finally { graphics.Restore(state); }
        using var border = new Pen(Color.FromArgb(200, 200, 200));
        graphics.DrawRectangle(border, frame.X, frame.Y, frame.Width - 1, frame.Height - 1);
    }

    internal static IReadOnlyList<string> DetailLines(Graphics graphics, string text, float width)
    {
        using var format = DetailFormat();
        format.FormatFlags |= StringFormatFlags.NoWrap;
        float Measure(string value) => graphics.MeasureString(value, DetailFont, int.MaxValue, format).Width;
        return WrapDetailText(text, width, Measure);
    }

    // Prefer whitespace boundaries, including Korean words. Only an overlong token (for example a URL)
    // may break inside itself; StringInfo keeps combining characters and emoji sequences together.
    internal static IReadOnlyList<string> WrapDetailText(string text, float width, Func<string, float> measure)
    {
        var result = new List<string>();
        foreach (string logical in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = "", space = "";
            foreach (Match token in WrapTokenRegex().Matches(logical))
            {
                string word = token.Value;
                if (string.IsNullOrWhiteSpace(word)) { space += word; continue; }
                if (measure(line + space + word) <= width) { line += space + word; space = ""; continue; }
                if (line.Length > 0) { result.Add(line); line = ""; }
                space = "";
                if (measure(word) <= width) { line = word; continue; }
                var elements = System.Globalization.StringInfo.GetTextElementEnumerator(word);
                while (elements.MoveNext())
                {
                    string element = elements.GetTextElement();
                    if (line.Length > 0 && measure(line + element) > width) { result.Add(line); line = ""; }
                    line += element;
                }
            }
            result.Add(line + space);
        }
        return result;
    }

    internal static StringFormat DetailFormat() => new(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormatFlags.MeasureTrailingSpaces,
        Trimming = StringTrimming.None
    };

    private static int ScaleDetail(int value, int dpi) => Math.Max(1, (int)Math.Round(value * dpi / 96.0));

    private void BindDetail(Control control, QuotaProvider provider)
    {
        detailOwners[control] = provider;
        control.MouseMove += (_, _) =>
        {
            CheckDetailPointer(pointerPosition());
            if (dismissedDetail == provider) return;
            detailLeaveDelay.Stop();
            if (details.Visible && pendingDetail == provider)
            {
                // A scrollable detail must not chase the pointer while it approaches the scrollbar.
                if (!details.VerticalScroll.Visible) ShowDetail(provider, pointerPosition());
            }
            else if (pendingDetail != provider)
            {
                HideDetail();
                pendingDetail = provider;
                detailDelay.Start();
                TrackDetailInput();
            }
        };
        control.MouseLeave += (_, _) => DeferDetailLeave();
    }

    private void DeferDetailLeave()
    {
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke((Action)(() =>
        {
            if (!IsDisposed) CheckDetailPointer(pointerPosition());
        }));
    }

    // MouseLeave can be missed by child controls or a non-activating popup. Check independently
    // while a hover is pending/visible; never extend the lifetime or repeatedly reset the leave grace.
    internal void CheckDetailPointer(Point screenPoint)
    {
        if (!Visible || FindForm() is not { Visible: true })
        {
            dismissedDetail = null;
            HideDetail();
            return;
        }
        if (dismissedDetail is { } dismissed && ProviderAt(screenPoint) != dismissed)
        {
            dismissedDetail = null;
            if (pendingDetail is null) HideDetail();
        }
        if (pendingDetail is null) return;
        if (ProviderAt(screenPoint) == pendingDetail || details.CanInteractAt(screenPoint))
        {
            detailLeaveDelay.Stop();
            return;
        }
        // Let the pointer cross the small gap to a scrollable popup, but do not leave it pinned.
        if (details.Visible && details.VerticalScroll.Visible)
        {
            if (!detailLeaveDelay.Enabled) detailLeaveDelay.Start();
        }
        else HideDetail();
    }

    internal void FinishDetailLeave(Point screenPoint)
    {
        detailLeaveDelay.Stop();
        if (ProviderAt(screenPoint) != pendingDetail && !details.CanInteractAt(screenPoint)) HideDetail();
    }

    internal System.Windows.Forms.Timer DetailDelayTimerForTest => detailDelay;
    internal System.Windows.Forms.Timer DetailLifetimeTimerForTest => detailLifetime;
    internal System.Windows.Forms.Timer DetailPointerMonitorTimerForTest => detailPointerMonitor;
    internal string LayoutKeyForTest => layoutKey;
    internal QuotaProvider? PendingDetailForTest => pendingDetail;
    internal QuotaProvider? DismissedDetailForTest => dismissedDetail;
    internal bool FilteringDetailInputForTest => filteringDetailInput;

    internal QuotaProvider? ProviderAt(Point screenPoint)
    {
        if (!Visible || !RectangleToScreen(ClientRectangle).Contains(screenPoint)) return null;
        foreach (var box in Controls.OfType<Panel>())
        {
            if (detailOwners.TryGetValue(box, out var provider) &&
                box.RectangleToScreen(box.ClientRectangle).Contains(screenPoint))
                return provider;
        }
        return null;
    }

    internal void ShowDetail(QuotaProvider provider, Point screenPoint)
    {
        if (dismissedDetail == provider) return;
        if (!providerDetails.TryGetValue(provider, out var text) || text.Length == 0 || FindForm() is not { } owner) return;
        if (pendingDetail != provider) detailLifetime.Stop();
        dismissedDetail = null;
        pendingDetail = provider;
        details.Display(owner, text, screenPoint, DeviceDpi);
        if (!detailLifetime.Enabled) detailLifetime.Start();
        TrackDetailInput();
    }

    private void TrackDetailInput()
    {
        var owner = FindForm();
        if (detailOwner != owner)
        {
            if (detailOwner is not null) detailOwner.VisibleChanged -= DetailOwnerVisibilityChanged;
            detailOwner = owner;
            if (detailOwner is not null) detailOwner.VisibleChanged += DetailOwnerVisibilityChanged;
        }
        if (!filteringDetailInput)
        {
            Application.AddMessageFilter(this);
            filteringDetailInput = true;
        }
        detailPointerMonitor.Start();
    }

    private void DetailOwnerVisibilityChanged(object? sender, EventArgs e)
    {
        // WinForms does not always raise the child's VisibleChanged when a top-level owner hides.
        if (detailOwner is { Visible: false }) { dismissedDetail = null; HideDetail(); }
    }

    private void StopDetailInput()
    {
        detailPointerMonitor.Stop();
        if (filteringDetailInput) Application.RemoveMessageFilter(this);
        filteringDetailInput = false;
        if (detailOwner is not null) detailOwner.VisibleChanged -= DetailOwnerVisibilityChanged;
        detailOwner = null;
    }

    private void DismissDetail()
    {
        dismissedDetail = pendingDetail ?? dismissedDetail;
        HideDetail();
    }

    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        if (pendingDetail is null) return false;
        // Filter the UI thread, not just the unfocused quota panel: Escape belongs to the owner,
        // and a click may target a label, bar, popup scrollbar, or another owner control.
        // Leave WM_SYSKEYDOWN (Alt+Escape) to Windows' window-switching shortcut.
        if (message.Msg == 0x0100 && (Keys)message.WParam.ToInt32() == Keys.Escape)
        {
            DismissDetail();
            return true;
        }
        if (message.Msg is 0x0201 or 0x0203 or 0x0204 or 0x0206 or 0x0207 or 0x0209 or 0x020B or 0x020D
            or 0x00A1 or 0x00A3 or 0x00A4 or 0x00A6 or 0x00A7 or 0x00A9 or 0x00AB or 0x00AD)
            DismissDetail(); // Do not consume the click; Refresh and other controls must still work.
        return false;
    }

    internal void HideDetail()
    {
        detailDelay.Stop();
        detailLifetime.Stop();
        detailLeaveDelay.Stop();
        pendingDetail = null;
        details.Hide();
        // Keep watching a dismissed Provider until the pointer actually leaves its box.
        // Text/layout refresh and movement among its children must not re-arm the popup.
        if (dismissedDetail is not null) TrackDetailInput();
        else
        {
            StopDetailInput();
        }
    }

    public void UpdateQuotas(IReadOnlyList<QuotaState> states, DateTimeOffset now,
        IReadOnlyDictionary<QuotaProvider, QuotaEarlyResetAlert>? recentEarlyResets = null,
        ApiCreditSectionText? credits = null)
    {
        var sections = QuotaPanelModel.Sections(states, now, recentEarlyResets);
        string key = DeviceDpi + "|" + QuotaPanelModel.LayoutKey(sections) + "|" + ApiCreditPanelModel.LayoutKey(credits);
        if (key != layoutKey)
        {
            HideDetail();
            layoutKey = key;
            AutoScrollPosition = Point.Empty;
            SuspendLayout();
            creditTip.RemoveAll();
            foreach (Control child in Controls.Cast<Control>().ToArray()) child.Dispose();
            headings.Clear(); scopes.Clear(); metadata.Clear(); rows.Clear(); bars.Clear(); detailOwners.Clear(); providerDetails.Clear();
            int y = 0;
            foreach (var section in sections)
            {
                var box = new Panel
                {
                    Name = section.Provider + "QuotaBox",
                    Location = new Point(0, Scale(y)),
                    Width = ClientSize.Width,
                    Margin = Padding.Empty,
                    BackColor = Color.White,
                    Cursor = Cursors.Default,
                    AccessibleName = section.Heading.Text
                };
                Controls.Add(box);
                BindDetail(box, section.Provider);
                int rowY = 4;
                headings[section.Provider] = AddRow(box, rowY, headingFont); rowY += 20;
                if (section.Scope is not null)
                {
                    scopes[section.Provider] = AddRow(box, rowY, rowFont); rowY += 20;
                }
                foreach (var line in section.Rows)
                {
                    var rowKey = (section.Provider, line.WindowId);
                    rows[rowKey] = AddRow(box, rowY, rowFont, quotaRow: true); rowY += 20;
                    if (line.WindowId.Length == 0) continue;
                    var bar = new QuotaBalanceBar { Location = new Point(Scale(8), Scale(rowY)),
                        Size = new Size(box.Width - Scale(16), Scale(6)), Name = section.Provider + "-" + line.WindowId + "BalanceBar" };
                    box.Controls.Add(bar);
                    BindDetail(bar, section.Provider);
                    bars[rowKey] = bar;
                    rowY += 14;
                }
                metadata[section.Provider] = AddRow(box, rowY, metaFont); rowY += 20;
                box.Height = Scale(rowY);
                y += rowY + 6;
            }
            creditRows.Clear();
            if (credits is not null)
            {
                var box = new Panel { Name = "ApiCreditBox", Location = new Point(0, Scale(y)),
                    Width = ClientSize.Width, BackColor = Color.White, Margin = Padding.Empty };
                Controls.Add(box);
                AddRow(box, 4, headingFont).Text = credits.Heading;
                int top = 25;
                foreach (var credit in credits.Rows)
                {
                    var summary = AddRow(box, top, rowFont);
                    summary.UseMnemonic = false;
                    top += 20;
                    var lines = new List<(Label, QuotaBalanceBar)>();
                    foreach (var item in credit.Bars)
                    {
                        var label = AddRow(box, top, metaFont, quotaRow: true);
                        top += 20;
                        var bar = new QuotaBalanceBar
                        {
                            Name = credit.Provider + "-" + item.BarId + "CreditBar",
                            Location = new Point(Scale(8), Scale(top)),
                            Size = new Size(box.Width - Scale(16), Scale(6))
                        };
                        box.Controls.Add(bar);
                        lines.Add((label, bar));
                        top += 14;
                    }
                    Label? overflow = null;
                    if (credit.OverflowBarCount > 0)
                    {
                        overflow = AddRow(box, top, metaFont);
                        top += 20;
                    }
                    creditRows.Add(new(summary, lines, overflow));
                }
                box.Height = Scale(top + 5);
                y += top + 11;
            }
            AutoScrollMinSize = new Size(0, Scale(Math.Max(0, y - 6)));
            ResumeLayout();
            PerformLayout(); // Recalculate scroll ranges after OnResize narrows the boxes.
        }
        for (int i = 0; credits is not null && i < credits.Rows.Count; i++)
        {
            var credit = credits.Rows[i];
            var row = creditRows[i];
            ApplyLine(row.Summary, new QuotaLine(credit.Text, credit.Tone, credit.Detail));
            SetCreditTip(row.Summary, credit.Detail);
            for (int j = 0; j < credit.Bars.Count; j++)
            {
                var item = credit.Bars[j];
                var (label, bar) = row.Lines[j];
                ApplyLine(label, new QuotaLine(item.Text, item.Tone, credit.Detail,
                    NameText: item.LabelText, ValueText: item.ValueText, ReadingText: item.ReadingText));
                var palette = credit.Provider switch
                {
                    ApiCreditProvider.Claude => QuotaProvider.Claude,
                    ApiCreditProvider.OpenAI => QuotaProvider.Codex,
                    ApiCreditProvider.GoogleAi => QuotaProvider.Gemini,
                    _ => throw new ArgumentOutOfRangeException(nameof(credits))
                };
                bar.UpdateBalance(palette, item.UsedPercent, item.Tone, item.ReadingText, credit.Detail, item.ElapsedPercent);
                SetCreditTip(label, credit.Detail);
                SetCreditTip(bar, credit.Detail);
            }
            if (row.Overflow is { } overflow)
            {
                ApplyLine(overflow, new QuotaLine(ApiCreditPanelModel.FormatOverflowText(credit.OverflowBarCount),
                    PanelTone.Muted, credit.Detail));
                SetCreditTip(overflow, credit.Detail);
            }
        }
        foreach (var section in sections)
        {
            providerDetails[section.Provider] = section.Detail;
            headings[section.Provider].Parent!.AccessibleName = section.Heading.Text;
            headings[section.Provider].Parent!.AccessibleDescription = providerDetails[section.Provider];
            ApplyLine(headings[section.Provider], section.Heading);
            if (section.Scope is { } scope) ApplyLine(scopes[section.Provider], scope);
            ApplyLine(metadata[section.Provider], section.Metadata);
            foreach (var line in section.Rows)
            {
                var rowKey = (section.Provider, line.WindowId);
                ApplyLine(rows[rowKey], line);
                if (line.UsedPercent is not { } used) continue;
                bars[rowKey].UpdateBalance(section.Provider, used, line.Tone,
                    section.Heading.Text + " · " + (line.ReadingText ?? line.Text), "", line.ElapsedPercent);
            }
        }
        if (!details.Visible || pendingDetail is not { } shown || !providerDetails.TryGetValue(shown, out var detail) ||
            details.IsCurrent(detail, DeviceDpi)) return;
        Point pointer = pointerPosition();
        if (ProviderAt(pointer) == shown)
            ShowDetail(shown, details.VerticalScroll.Visible ? details.AnchorPoint : pointer);
        else if (details.CanInteractAt(pointer))
            ShowDetail(shown, details.AnchorPoint);
    }

    // Text and tone come from the shared model; the Windows palette stays local.
    private void ApplyLine(Label label, QuotaLine line)
    {
        label.Text = line.Text;
        label.ForeColor = line.Tone switch
        {
            PanelTone.Good => Color.FromArgb(25, 115, 75),
            PanelTone.Caution => Color.DarkOrange,
            PanelTone.Danger => Color.Firebrick,
            PanelTone.Muted => Color.DimGray,
            _ => SystemColors.ControlText
        };
        // The shared reading includes the unellipsized name, values and this row's comparison once.
        // Whole-Provider tooltips remain independent of the two painted text regions.
        if (label is RowLabel row) row.UpdateRow(line);
        else label.AccessibleDescription = line.Detail;
    }

    internal static string ResetCountdown(DateTimeOffset? reset, DateTimeOffset now) =>
        DisplayFormatting.ResetCountdown(reset, now);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        foreach (var box in Controls.OfType<Panel>()) box.Width = ClientSize.Width;
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (sizingBoxes) return;
        sizingBoxes = true;
        try
        {
            foreach (var box in Controls.OfType<Panel>())
            {
                box.Width = ClientSize.Width;
                foreach (Control child in box.Controls)
                    child.Width = Math.Max(0, box.ClientSize.Width - Scale(16));
            }
        }
        finally { sizingBoxes = false; }
    }

    private void SetCreditTip(Control control, string detail)
    {
        if (creditTip.GetToolTip(control) != detail) creditTip.SetToolTip(control, detail);
    }

    private Label AddRow(Panel box, int y, Font font, bool quotaRow = false)
    {
        Label label = quotaRow ? new RowLabel() : new Label();
        label.Location = new Point(Scale(8), Scale(y));
        label.Size = new Size(box.Width - Scale(16), Scale(19));
        label.Font = font;
        label.AutoEllipsis = !quotaRow;
        label.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        box.Controls.Add(label);
        if (detailOwners.TryGetValue(box, out var owner)) BindDetail(label, owner);
        return label;
    }

    // Keep the original Label/Text/control bounds for compatibility. Only its painting is split:
    // reserve the native-measured value width first, then fit the name with the shared policy.
    internal sealed class RowLabel : Label
    {
        private const TextFormatFlags RowFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding;
        internal string? NameText { get; private set; }
        internal string? ValueText { get; private set; }
        internal string VisibleName { get; private set; } = "";
        internal Rectangle NameBounds { get; private set; }
        internal Rectangle ValueBounds { get; private set; }
        internal bool ValueFits { get; private set; }
        private (string Name, string Value, Size Size, int Dpi, Font Font, float DpiX)? measured;

        public RowLabel() => SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        internal void UpdateRow(QuotaLine line)
        {
            bool changed = NameText != line.NameText || ValueText != line.ValueText;
            NameText = line.NameText;
            ValueText = line.ValueText;
            AutoEllipsis = NameText is null || ValueText is null;
            AccessibleName = line.ReadingText ?? line.Text;
            AccessibleDescription = line.UsedPercent.HasValue ? "" : line.Detail;
            if (changed) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (NameText is null || ValueText is null) { base.OnPaint(e); return; }
            DrawRow(e.Graphics, DeviceDpi);
        }

        // The smoke bitmap checks use the same painter, with explicit DPI and synthetic text only.
        internal void DrawRow(Graphics graphics, int dpi)
        {
            if (NameText is null || ValueText is null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            var key = (NameText, ValueText, ClientSize, dpi, Font, graphics.DpiX);
            if (measured != key)
            {
                MeasureRow(graphics, dpi, NameText, ValueText);
                measured = key;
            }
            if (NameBounds.Width > 0)
                TextRenderer.DrawText(graphics, VisibleName, Font, NameBounds, ForeColor, RowFlags);
            TextRenderer.DrawText(graphics, ValueText, Font, ValueBounds, ForeColor, RowFlags);
        }

        private void MeasureRow(Graphics graphics, int dpi, string name, string value)
        {
            Size Measure(string text) => TextRenderer.MeasureText(graphics, text, Font,
                new Size(int.MaxValue, int.MaxValue), RowFlags);
            Size valueSize = Measure(value);
            ValueFits = valueSize.Width <= ClientSize.Width && valueSize.Height <= ClientSize.Height;
            int gap = Math.Max(1, (int)Math.Round(6.0 * dpi / 96));
            int valueWidth = Math.Min(ClientSize.Width, valueSize.Width);
            ValueBounds = new Rectangle(ClientSize.Width - valueWidth, 0, valueWidth, ClientSize.Height);
            NameBounds = new Rectangle(0, 0, Math.Max(0, ValueBounds.Left - gap), ClientSize.Height);
            VisibleName = DisplayFormatting.MiddleEllipsis(name, NameBounds.Width, text => Measure(text).Width);
        }
    }

    private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopDetailInput();
            creditTip.Dispose(); detailDelay.Dispose(); detailLifetime.Dispose(); detailLeaveDelay.Dispose(); detailPointerMonitor.Dispose(); details.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) { headingFont.Dispose(); rowFont.Dispose(); metaFont.Dispose(); }
    }
}
