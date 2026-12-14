namespace YambSetup;

internal sealed class LanguageForm : Form
{
    internal static readonly Color PageColor = Color.FromArgb(11, 21, 36);
    internal static readonly Color CardColor = Color.FromArgb(19, 31, 51);
    internal static readonly Color MutedColor = Color.FromArgb(157, 176, 200);
    internal static readonly Color InkColor = Color.FromArgb(224, 234, 246);

    private readonly InstallerText _text = InstallerText.For(InstallerText.SystemDefault);
    private readonly HeaderPanel _header;
    private readonly AccentButton _serbianButton = new();
    private readonly AccentButton _englishButton = new();
    private readonly AccentButton _cancelButton = new();

    public InstallerText SelectedText { get; private set; } = InstallerText.For(InstallerText.SystemDefault);

    public LanguageForm()
    {
        Text = _text.LanguageWindowTitle;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(700, 500);
        BackColor = PageColor;
        ForeColor = InkColor;
        Font = new Font("Segoe UI", 9.75F);
        DoubleBuffered = true;

        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // Cosmetic only.
        }

        _header = new HeaderPanel(
            _text.LanguageHeaderOverline,
            _text.LanguageGameSubtitle,
            _text.LanguageVersionLine(SetupForm.ReadVersion()))
        {
            Dock = DockStyle.Top,
            Height = 164
        };

        var content = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PageColor
        };

        var heading = new Label
        {
            Text = _text.LanguageHeading,
            AutoSize = true,
            Location = new Point(32, 20),
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = InkColor,
            BackColor = Color.Transparent
        };

        var headingAlt = new Label
        {
            Text = _text.LanguageHeadingAlt,
            AutoSize = true,
            Location = new Point(34, 54),
            Font = new Font("Segoe UI", 10F),
            ForeColor = MutedColor,
            BackColor = Color.Transparent
        };

        var sub = new Label
        {
            Text = _text.LanguageSubheading,
            AutoSize = true,
            Location = new Point(34, 80),
            Font = new Font("Segoe UI", 9.25F),
            ForeColor = MutedColor,
            BackColor = Color.Transparent
        };

        var subAlt = new Label
        {
            Text = _text.LanguageSubheadingAlt,
            AutoSize = true,
            Location = new Point(34, 100),
            Font = new Font("Segoe UI", 9.25F),
            ForeColor = MutedColor,
            BackColor = Color.Transparent
        };

        var srCard = BuildLanguageCard(
            "SR", _text.SerbianTitle, _text.SerbianSubtitle, new Point(32, 136), _serbianButton);
        var enCard = BuildLanguageCard(
            "EN", _text.EnglishTitle, _text.EnglishSubtitle, new Point(354, 136), _englishButton);

        _serbianButton.Click += (_, _) => Choose(InstallerLanguage.Serbian);
        _englishButton.Click += (_, _) => Choose(InstallerLanguage.English);

        var hint = new Label
        {
            Text = _text.LanguageHint,
            AutoSize = false,
            Location = new Point(34, 278),
            Size = new Size(500, 22),
            Font = new Font("Segoe UI", 9F),
            ForeColor = MutedColor,
            BackColor = Color.Transparent
        };

        _cancelButton.Text = _text.Cancel;
        _cancelButton.Variant = ButtonVariant.Secondary;
        _cancelButton.Size = new Size(120, 42);
        _cancelButton.Location = new Point(548, 286);
        _cancelButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        content.Controls.Add(heading);
        content.Controls.Add(headingAlt);
        content.Controls.Add(sub);
        content.Controls.Add(subAlt);
        content.Controls.Add(srCard);
        content.Controls.Add(enCard);
        content.Controls.Add(hint);
        content.Controls.Add(_cancelButton);

        Controls.Add(content);
        Controls.Add(_header);

        AcceptButton = _serbianButton;
        CancelButton = _cancelButton;
    }

    private static CardPanel BuildLanguageCard(string badge, string title, string subtitle, Point location, AccentButton button)
    {
        var card = new CardPanel
        {
            Location = location,
            Size = new Size(314, 126),
            FillColor = CardColor
        };

        var badgePanel = new BadgePanel(badge)
        {
            Location = new Point(18, 18),
            Size = new Size(52, 52)
        };

        var titleLabel = new Label
        {
            Text = title,
            AutoSize = true,
            Location = new Point(82, 20),
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = InkColor,
            BackColor = Color.Transparent
        };

        var subtitleLabel = new Label
        {
            Text = subtitle,
            AutoSize = false,
            Location = new Point(84, 54),
            Size = new Size(206, 22),
            Font = new Font("Segoe UI", 9.25F),
            ForeColor = MutedColor,
            BackColor = Color.Transparent
        };

        button.Text = "→";
        button.Variant = ButtonVariant.Primary;
        button.Size = new Size(46, 38);
        button.Location = new Point(250, 72);
        button.Font = new Font("Segoe UI", 11F, FontStyle.Bold);

        card.Controls.Add(badgePanel);
        card.Controls.Add(titleLabel);
        card.Controls.Add(subtitleLabel);
        card.Controls.Add(button);

        // Make the whole card clickable.
        card.Cursor = Cursors.Hand;
        card.Click += (_, _) => button.PerformClick();
        badgePanel.Click += (_, _) => button.PerformClick();
        titleLabel.Click += (_, _) => button.PerformClick();
        subtitleLabel.Click += (_, _) => button.PerformClick();

        return card;
    }

    private void Choose(InstallerLanguage language)
    {
        SelectedText = InstallerText.For(language);
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _header.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class BadgePanel : Panel
{
    private readonly string _text;

    public BadgePanel(string text)
    {
        _text = text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5F, 0.5F, Width - 1F, Height - 1F);
        using var path = Ui.Rounded(rect, 12F * DeviceDpi / 96F);
        using var fill = new SolidBrush(Color.FromArgb(24, 52, 84));
        using var border = new Pen(Color.FromArgb(64, 111, 163), 1F);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);

        TextRenderer.DrawText(
            e.Graphics,
            _text,
            new Font("Segoe UI", 10F, FontStyle.Bold),
            ClientRectangle,
            Color.FromArgb(154, 201, 238),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}
