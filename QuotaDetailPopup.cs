namespace AiBurgerClock;

// A non-activating, pointer-anchored Windows popup avoids native ToolTip's pre-resize positioning.
internal sealed class QuotaDetailPopup : Form
{
    internal string DetailText { get; private set; } = "";
    private int detailDpi = 96;
    private int measuredAreaWidth;
    private int measuredAreaHeight;
    private Size measuredSize;
    private IReadOnlyList<string> lines = [];
    private LinkLabel? aiStudioLink;
    private Action? openAiStudioLink;
    private int footerHeight;
    internal Point AnchorPoint { get; private set; }
    internal Size ContentSize { get; private set; }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var parameters = base.CreateParams; parameters.ExStyle |= 0x08000000 | 0x00000080; return parameters; }
    }

    public QuotaDetailPopup()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        AutoScroll = true;
        BackColor = Color.White;
        // An owned window already stays above its owner. Form.TopMost would focus it during Show,
        // even with ShowWithoutActivation, and trigger the status window's Deactivate/auto-hide.
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.ToolTip;
        AccessibleName = "계정 한도 상세";
        Scroll += (_, _) => Invalidate();
    }

    internal bool HasInteractiveArea => VerticalScroll.Visible || openAiStudioLink is not null;
    internal bool CanInteractAt(Point point) => Visible && HasInteractiveArea && Bounds.Contains(point);

    internal bool IsCurrent(string text, int dpi)
    {
        if (DetailText != text || detailDpi != dpi) return false;
        var area = Screen.FromPoint(AnchorPoint).WorkingArea;
        return measuredAreaWidth == area.Width && measuredAreaHeight == area.Height;
    }

    internal static Rectangle Place(Point pointer, Size size, Rectangle area, int dpi)
    {
        int gap = Math.Max(1, (int)Math.Round(16 * dpi / 96.0));
        // Overflow stays on-screen; Display enables vertical scrolling rather than discarding detail.
        size = new Size(Math.Min(size.Width, area.Width), Math.Min(size.Height, Math.Max(1, area.Height - gap)));
        int x = pointer.X + gap;
        int y = pointer.Y + gap;
        if (x + size.Width > area.Right) x = pointer.X - gap - size.Width;
        if (y + size.Height > area.Bottom) y = pointer.Y - gap - size.Height;
        x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - size.Width));
        y = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - size.Height));
        return new Rectangle(new Point(x, y), size);
    }

    internal void Display(Form owner, string text, Point pointer, int dpi, Action? openAiStudio = null)
    {
        var area = Screen.FromPoint(pointer).WorkingArea;
        bool changed = DetailText != text || detailDpi != dpi || (openAiStudioLink is null) != (openAiStudio is null);
        openAiStudioLink = openAiStudio;
        if (openAiStudio is not null && aiStudioLink is null)
        {
            aiStudioLink = new LinkLabel
            {
                Text = "AI Studio 공식 상태 페이지 열기",
                AccessibleDescription = ProviderStatusPages.AiStudio.AbsoluteUri,
                AutoSize = true,
                BackColor = Color.White
            };
            aiStudioLink.LinkClicked += (_, _) => openAiStudioLink?.Invoke();
            Controls.Add(aiStudioLink);
        }
        if (aiStudioLink is not null) aiStudioLink.Visible = openAiStudio is not null;
        footerHeight = openAiStudio is null ? 0 : Math.Max(aiStudioLink!.PreferredHeight + 6, (int)Math.Round(26 * dpi / 96.0));
        bool layoutChanged = changed || measuredAreaWidth != area.Width || measuredAreaHeight != area.Height || measuredSize.IsEmpty;
        if (layoutChanged)
        {
            using var graphics = owner.CreateGraphics();
            measuredSize = WithFooter(AccountQuotaView.MeasureDetail(graphics, text, dpi, area.Width, out lines));
            measuredAreaWidth = area.Width;
            measuredAreaHeight = area.Height;
            // A first long detail needs native scrollbar metrics before remeasuring its client width.
            _ = Handle;
            // Reset before laying out another Provider so a previous long detail cannot narrow it.
            AutoScrollMinSize = Size.Empty;
            AutoScrollPosition = Point.Empty;
            Bounds = Place(pointer, measuredSize, area, dpi);
            ContentSize = measuredSize;
            if (measuredSize.Height > ClientSize.Height)
            {
                AutoScrollMinSize = new Size(0, measuredSize.Height);
                PerformLayout();
                // The native vertical scrollbar reduces the text area but not the popup's fixed outer width.
                ContentSize = WithFooter(AccountQuotaView.MeasureDetail(graphics, text, dpi, area.Width, out lines, ClientSize.Width));
                measuredSize = new Size(measuredSize.Width, ContentSize.Height);
                AutoScrollMinSize = new Size(0, ContentSize.Height);
            }
        }
        if (changed)
        {
            DetailText = text;
            detailDpi = dpi;
            AccessibleDescription = openAiStudio is null ? text : text + "\n" + ProviderStatusPages.AiStudio.AbsoluteUri;
        }
        AnchorPoint = pointer;
        Bounds = Place(pointer, measuredSize, area, dpi);
        if (aiStudioLink is not null && openAiStudio is not null)
            aiStudioLink.Location = new Point((int)Math.Round(8 * dpi / 96.0),
                AutoScrollPosition.Y + ContentSize.Height - footerHeight);
        if (layoutChanged) Invalidate();
        if (!Visible) Show(owner);
    }

    private Size WithFooter(Size textSize) => new(textSize.Width, textSize.Height + footerHeight);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var content = new Rectangle(0, AutoScrollPosition.Y, ClientSize.Width, Math.Max(0, ContentSize.Height - footerHeight));
        AccountQuotaView.DrawDetail(e.Graphics, content, lines, detailDpi, ClientRectangle);
    }

    protected override void WndProc(ref Message message)
    {
        // Like a native tooltip, the popup must not intercept hover/clicks on the quota card below it.
        // Scrollbars and the status link accept input without activating the popup.
        if (message.Msg == 0x0084 && !VerticalScroll.Visible)
        {
            long packed = message.LParam.ToInt64();
            var point = PointToClient(new Point(unchecked((short)packed), unchecked((short)(packed >> 16))));
            if (openAiStudioLink is null || aiStudioLink is null || !aiStudioLink.Bounds.Contains(point))
            {
                message.Result = new IntPtr(-1); // HTTRANSPARENT
                return;
            }
        }
        base.WndProc(ref message);
    }
}
