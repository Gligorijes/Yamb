using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;

namespace YambSetup;

internal sealed class SetupForm : Form
{
    internal static readonly Color PageColor = Color.FromArgb(11, 21, 36);
    internal static readonly Color CardColor = Color.FromArgb(19, 31, 51);
    internal static readonly Color FieldColor = Color.FromArgb(14, 25, 41);
    internal static readonly Color BorderColor = Color.FromArgb(38, 55, 79);
    internal static readonly Color AccentColor = Color.FromArgb(43, 124, 185);
    internal static readonly Color AccentHoverColor = Color.FromArgb(61, 147, 209);
    internal static readonly Color InkColor = Color.FromArgb(224, 234, 246);
    internal static readonly Color MutedColor = Color.FromArgb(157, 176, 200);
    internal static readonly Color SuccessColor = Color.FromArgb(102, 211, 153);
    internal static readonly Color ErrorColor = Color.FromArgb(224, 108, 117);

    private readonly InstallerText _text;
    private readonly Func<string, bool, bool, InstallerText, SetupResult> _install;
    private readonly Func<bool, InstallerText, SetupResult> _uninstall;
    private readonly HeaderPanel _header;
    private readonly TextBox _pathBox = new();
    private readonly CheckBox _desktopShortcut = new();
    private readonly CheckBox _runAfterInstall = new();
    private readonly Label _status = new();
    private readonly AccentButton _installButton = new();
    private readonly AccentButton _closeButton = new();
    private readonly AccentButton _uninstallButton = new();

    public SetupForm(
        InstallerText text,
        Func<string, bool, bool, InstallerText, SetupResult> installAction,
        Func<bool, InstallerText, SetupResult> uninstallAction,
        string defaultDirectory)
    {
        _text = text;
        _install = installAction;
        _uninstall = uninstallAction;

        Text = text.WindowTitle;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(700, 560);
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
            // The icon is cosmetic.
        }

        _header = new HeaderPanel(text.HeaderOverline, text.GameSubtitle, text.VersionLine(ReadVersion()))
        {
            Dock = DockStyle.Top,
            Height = 164
        };

        var content = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = PageColor
        };

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 84,
            BackColor = PageColor
        };

        var card = BuildCard(defaultDirectory);

        _status.AutoSize = false;
        _status.Location = new Point(32, 260);
        _status.Size = new Size(636, 44);
        _status.Font = new Font("Segoe UI", 9.5F);
        _status.ForeColor = MutedColor;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.UseMnemonic = false;

        ConfigureButton(_installButton, text.Install, ButtonVariant.Primary, new Size(170, 44));
        ConfigureButton(_closeButton, text.Close, ButtonVariant.Secondary, new Size(120, 44));
        ConfigureButton(_uninstallButton, text.Uninstall, ButtonVariant.Ghost, new Size(110, 40));

        _installButton.Click += (_, _) => StartInstall();
        _closeButton.Click += (_, _) => Close();
        _uninstallButton.Click += (_, _) => StartUninstall();

        // Explicit layout (no FlowLayoutPanel) to avoid DPI/autosize glitches.
        _installButton.Location = new Point(498, 20);
        _closeButton.Location = new Point(366, 20);
        _uninstallButton.Location = new Point(32, 22);

        footer.Controls.Add(_uninstallButton);
        footer.Controls.Add(_closeButton);
        footer.Controls.Add(_installButton);

        content.Controls.Add(card);
        content.Controls.Add(_status);
        Controls.Add(content);
        Controls.Add(footer);
        Controls.Add(_header);

        AcceptButton = _installButton;
        CancelButton = _closeButton;
    }

    private Panel BuildCard(string defaultDirectory)
    {
        var card = new CardPanel
        {
            Location = new Point(28, 18),
            Size = new Size(644, 228)
        };

        var pathLabel = MakeLabel(_text.FolderLabel, InkColor, 9.75F, FontStyle.Bold);
        pathLabel.Location = new Point(24, 20);

        var field = new CardPanel
        {
            Location = new Point(24, 48),
            Size = new Size(430, 40),
            Radius = 10,
            FillColor = FieldColor
        };

        _pathBox.Text = defaultDirectory;
        _pathBox.ReadOnly = true;
        _pathBox.BorderStyle = BorderStyle.None;
        _pathBox.BackColor = FieldColor;
        _pathBox.ForeColor = Color.FromArgb(215, 227, 244);
        _pathBox.Font = new Font("Segoe UI", 10F);
        _pathBox.Location = new Point(12, 10);
        _pathBox.Width = field.Width - 24;
        field.Controls.Add(_pathBox);

        var browse = new AccentButton();
        ConfigureButton(browse, _text.Browse, ButtonVariant.Secondary, new Size(150, 40));
        browse.Location = new Point(466, 48);
        browse.Margin = Padding.Empty;
        browse.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        browse.Click += (_, _) => Browse();

        var info = MakeLabel(_text.Info, MutedColor, 9F, FontStyle.Regular);
        info.AutoSize = false;
        info.Location = new Point(24, 102);
        info.Size = new Size(596, 38);

        _desktopShortcut.Text = _text.DesktopShortcut;
        _desktopShortcut.AutoSize = true;
        _desktopShortcut.Location = new Point(24, 148);
        _desktopShortcut.ForeColor = InkColor;
        _desktopShortcut.BackColor = Color.Transparent;
        _desktopShortcut.Checked = true;

        _runAfterInstall.Text = _text.RunAfterInstall;
        _runAfterInstall.AutoSize = true;
        _runAfterInstall.Location = new Point(24, 176);
        _runAfterInstall.ForeColor = InkColor;
        _runAfterInstall.BackColor = Color.Transparent;
        _runAfterInstall.Checked = true;

        card.Controls.Add(pathLabel);
        card.Controls.Add(field);
        card.Controls.Add(browse);
        card.Controls.Add(info);
        card.Controls.Add(_desktopShortcut);
        card.Controls.Add(_runAfterInstall);
        return card;
    }

    private void Browse()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = _text.BrowseDescription,
            SelectedPath = _pathBox.Text,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _pathBox.Text = dialog.SelectedPath;
    }

    private void StartInstall()
    {
        _status.ForeColor = MutedColor;
        _status.Text = _text.Installing;
        SetBusy(true);
        Application.DoEvents();

        SetupResult result;
        try
        {
            result = _install(_pathBox.Text, _desktopShortcut.Checked, false, _text);
        }
        finally
        {
            SetBusy(false);
        }

        ShowResult(result);
        if (!result.Success) return;

        _installButton.Text = _text.Installed;
        _installButton.Enabled = false;
        _closeButton.Focus();

        if (!_runAfterInstall.Checked || result.ExecutablePath is not { } executable) return;

        try
        {
            Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable) ?? string.Empty,
                UseShellExecute = true
            });
            Close();
        }
        catch (Exception ex)
        {
            _status.ForeColor = ErrorColor;
            _status.Text = _text.LaunchFailed(ex.Message);
        }
    }

    private void StartUninstall()
    {
        _status.ForeColor = MutedColor;
        _status.Text = _text.Removing;
        Application.DoEvents();

        var result = _uninstall(false, _text);
        if (result.Canceled)
        {
            _status.Text = string.Empty;
            return;
        }

        ShowResult(result);
        if (result.Success)
        {
            _installButton.Text = _text.Install;
            _installButton.Enabled = true;
        }
    }

    private void ShowResult(SetupResult result)
    {
        _status.ForeColor = result.Success ? SuccessColor : ErrorColor;
        _status.Text = result.Message;
    }

    private void SetBusy(bool busy)
    {
        UseWaitCursor = busy;
        _installButton.Enabled = !busy;
        _uninstallButton.Enabled = !busy;
        _closeButton.Enabled = !busy;
    }

    private static void ConfigureButton(AccentButton button, string text, ButtonVariant variant, Size size)
    {
        button.Text = text;
        button.Variant = variant;
        button.Size = size;
        button.Margin = Padding.Empty;
    }

    private static Label MakeLabel(string text, Color color, float size, FontStyle style) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = color,
        Font = new Font("Segoe UI", size, style),
        BackColor = Color.Transparent
    };

    internal static string ReadVersion()
    {
        string version = typeof(SetupForm).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "1.0.0";
        int metadata = version.IndexOf('+');
        return metadata >= 0 ? version[..metadata] : version;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _header.Dispose();
        base.Dispose(disposing);
    }
}

internal enum ButtonVariant
{
    Primary,
    Secondary,
    Ghost
}

internal static class Ui
{
    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Mix(Color a, Color b, float amount)
    {
        amount = Math.Clamp(amount, 0F, 1F);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * amount),
            (int)(a.R + (b.R - a.R) * amount),
            (int)(a.G + (b.G - a.G) * amount),
            (int)(a.B + (b.B - a.B) * amount));
    }
}

internal sealed class CardPanel : Panel
{
    private float _radius = 16F;

    public CardPanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.FromArgb(19, 31, 51);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Radius
    {
        get => _radius;
        set
        {
            _radius = value;
            UpdateRegion();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor
    {
        get => BackColor;
        set => BackColor = value;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color OutlineColor { get; set; } = Color.FromArgb(38, 55, 79);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(0.5F, 0.5F, Width - 1F, Height - 1F);
        float radius = Radius * DeviceDpi / 96F;
        using var path = Ui.Rounded(bounds, radius);
        using var outline = new Pen(OutlineColor, 1F);
        e.Graphics.DrawPath(outline, path);
    }

    private void UpdateRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        float radius = Radius * DeviceDpi / 96F;
        using var path = Ui.Rounded(new RectangleF(0, 0, Width, Height), radius);
        Region?.Dispose();
        Region = new Region(path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Region?.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class AccentButton : Button
{
    private bool _hover;
    private bool _pressed;

    public AccentButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.ResizeRedraw,
            true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.BorderColor = Color.FromArgb(0, 255, 255, 255);
        FlatAppearance.MouseDownBackColor = Color.Transparent;
        FlatAppearance.MouseOverBackColor = Color.Transparent;
        BackColor = Color.Transparent;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 10F, FontStyle.Bold);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonVariant Variant { get; set; }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Parent?.BackColor ?? SetupForm.PageColor);

        var bounds = new RectangleF(0.5F, 0.5F, Width - 1F, Height - 1F);
        using var path = Ui.Rounded(bounds, 12F * DeviceDpi / 96F);

        Color fill;
        Color text;
        Color outline;

        if (!Enabled)
        {
            fill = Color.FromArgb(36, 48, 66);
            text = Color.FromArgb(120, 136, 158);
            outline = fill;
        }
        else if (Variant == ButtonVariant.Primary)
        {
            fill = _pressed
                ? Ui.Mix(SetupForm.AccentColor, Color.Black, 0.18F)
                : _hover ? SetupForm.AccentHoverColor : SetupForm.AccentColor;
            text = Color.White;
            outline = fill;
        }
        else if (Variant == ButtonVariant.Secondary)
        {
            fill = _hover ? Color.FromArgb(30, 45, 68) : Color.FromArgb(17, 29, 47);
            text = SetupForm.InkColor;
            outline = _hover ? SetupForm.AccentHoverColor : Color.FromArgb(62, 84, 112);
        }
        else
        {
            fill = _hover ? Color.FromArgb(24, 36, 56) : Color.Transparent;
            text = _hover ? SetupForm.InkColor : Color.FromArgb(150, 169, 192);
            outline = Color.Transparent;
        }

        if (fill.A > 0)
        {
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, path);
        }

        if (outline.A > 0)
        {
            using var pen = new Pen(outline, 1F);
            graphics.DrawPath(pen, path);
        }

        TextRenderer.DrawText(
            graphics,
            Text,
            Font,
            ClientRectangle,
            text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -6, -6), text, fill);
    }
}

internal sealed class HeaderPanel : Panel
{
    private static readonly int[] DiceValues = [2, 5, 6, 3, 4];
    private static readonly float[] DiceAngles = [-10F, 7F, -3F, 10F, -8F];
    private readonly string _overline;
    private readonly string _subtitle;
    private readonly string _version;

    public HeaderPanel(string overline, string subtitle, string version)
    {
        _overline = overline;
        _subtitle = subtitle;
        _version = version;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = Color.FromArgb(14, 34, 56);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(BackColor);
        float scale = DeviceDpi / 96F;

        using (var background = new LinearGradientBrush(
                   ClientRectangle,
                   Color.FromArgb(12, 31, 53),
                   Color.FromArgb(17, 58, 92),
                   20F))
        {
            graphics.FillRectangle(background, ClientRectangle);
        }

        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(Width - 320 * scale, -130 * scale, 380 * scale, 320 * scale);
            using var glowBrush = new PathGradientBrush(glow)
            {
                CenterColor = Color.FromArgb(55, 79, 160, 224),
                SurroundColors = [Color.FromArgb(0, 79, 160, 224)]
            };
            graphics.FillPath(glowBrush, glow);
        }

        using (var titleFont = new Font("Segoe UI", 30F, FontStyle.Bold))
        using (var overlineFont = new Font("Segoe UI", 8.25F, FontStyle.Bold))
        using (var subtitleFont = new Font("Segoe UI", 10.5F))
        using (var metaFont = new Font("Segoe UI", 8.5F))
        {
            TextRenderer.DrawText(
                graphics,
                _overline,
                overlineFont,
                new Rectangle(34, 24, 420, 18),
                Color.FromArgb(168, 202, 226),
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(
                graphics,
                "Yamb",
                titleFont,
                new Rectangle(30, 44, 300, 58),
                Color.White,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(
                graphics,
                _subtitle,
                subtitleFont,
                new Rectangle(34, 104, 360, 24),
                Color.FromArgb(192, 212, 232),
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(
                graphics,
                _version,
                metaFont,
                new Rectangle(34, 128, 360, 20),
                Color.FromArgb(132, 156, 184),
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            using var accent = new SolidBrush(Color.FromArgb(79, 160, 224));
            graphics.FillRectangle(accent, 34 * scale, 150 * scale, 68 * scale, 3 * scale);
        }

        float dieSize = 42 * scale;
        float gap = 8 * scale;
        float total = DiceValues.Length * dieSize + (DiceValues.Length - 1) * gap;
        float startX = Width - total - 36 * scale;
        float startY = (Height - dieSize) / 2F - 2 * scale;

        for (int i = 0; i < DiceValues.Length; i++)
        {
            var bounds = new RectangleF(startX + i * (dieSize + gap), startY, dieSize, dieSize);
            DrawDie(graphics, bounds, DiceValues[i], DiceAngles[i], scale);
        }
    }

    private static void DrawDie(Graphics graphics, RectangleF bounds, int value, float angle, float scale)
    {
        var state = graphics.Save();
        try
        {
            graphics.TranslateTransform(bounds.Left + bounds.Width / 2F, bounds.Top + bounds.Height / 2F);
            graphics.RotateTransform(angle);
            var face = new RectangleF(-bounds.Width / 2F, -bounds.Height / 2F, bounds.Width, bounds.Height);
            using var path = Ui.Rounded(face, 9F * scale);

            using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            {
                graphics.TranslateTransform(2F * scale, 3F * scale);
                graphics.FillPath(shadow, path);
                graphics.TranslateTransform(-2F * scale, -3F * scale);
            }

            using (var faceBrush = new LinearGradientBrush(
                       face,
                       Color.FromArgb(255, 252, 245),
                       Color.FromArgb(226, 216, 198),
                       60F))
            {
                graphics.FillPath(faceBrush, path);
            }

            using (var border = new Pen(Color.FromArgb(110, 30, 42, 58), 1F))
                graphics.DrawPath(border, path);

            float pip = bounds.Width * 0.15F;
            using var pipBrush = new SolidBrush(Color.FromArgb(24, 38, 56));
            foreach (var (row, column) in Pips(value))
            {
                float x = face.Left + face.Width * (0.26F + column * 0.24F);
                float y = face.Top + face.Height * (0.26F + row * 0.24F);
                graphics.FillEllipse(pipBrush, x - pip / 2F, y - pip / 2F, pip, pip);
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private static IEnumerable<(int Row, int Column)> Pips(int value) => value switch
    {
        1 => [(1, 1)],
        2 => [(0, 0), (2, 2)],
        3 => [(0, 0), (1, 1), (2, 2)],
        4 => [(0, 0), (0, 2), (2, 0), (2, 2)],
        5 => [(0, 0), (0, 2), (1, 1), (2, 0), (2, 2)],
        6 => [(0, 0), (0, 2), (1, 0), (1, 2), (2, 0), (2, 2)],
        _ => []
    };
}
