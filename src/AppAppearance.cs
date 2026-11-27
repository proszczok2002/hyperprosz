using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace HyperProsz;

internal static class AppAppearance
{
    internal static readonly Color DarkSurface = Color.FromArgb(26, 39, 56);
    internal static readonly Color DarkInput = Color.FromArgb(12, 20, 31);
    internal static readonly Color DarkText = Color.FromArgb(244, 248, 252);
    private static readonly Color DarkHighlight = Color.FromArgb(50, 75, 102);
    private static readonly Color DarkBorder = Color.FromArgb(126, 146, 169);

    private static bool UseDark(AppTheme theme) => !SystemInformation.HighContrast && theme switch
    {
        AppTheme.Dark => true,
        AppTheme.System => Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0,
        _ => false
    };

    internal static void ConfigureNative(AppTheme theme) => Application.SetColorMode(
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && UseDark(theme)
            ? SystemColorMode.Dark : SystemColorMode.Classic);

    internal static void Apply(Form form, AppTheme theme, ContextMenuStrip? trayMenu = null)
    {
        bool dark = UseDark(theme);
        form.HandleCreated += (_, _) => ApplyTitleBar(form, UseDark(theme));
        form.SystemColorsChanged += (_, _) =>
        {
            dark = UseDark(theme);
            ConfigureNative(theme);
            ColorControls(form, dark);
            ApplyTitleBar(form, dark);
            if (trayMenu is not null)
                ColorMenu(trayMenu, dark);
        };
        ColorControls(form, dark);
        if (form.IsHandleCreated)
            ApplyTitleBar(form, dark);
        if (trayMenu is not null)
            ColorMenu(trayMenu, dark);
    }

    private static void ColorControls(Control control, bool dark)
    {
        bool input = control is TextBoxBase or ComboBox or ListBox or UpDownBase;
        bool nativeButton = control is ButtonBase and not CheckBox;
        if (control is TabPage page)
            page.UseVisualStyleBackColor = false;
        control.BackColor = dark && !nativeButton ? (input ? DarkInput : DarkSurface)
            : (input ? SystemColors.Window : SystemColors.Control);
        control.ForeColor = dark && !nativeButton ? DarkText
            : (input ? SystemColors.WindowText : SystemColors.ControlText);
        if (nativeButton && control is ButtonBase button)
            button.UseVisualStyleBackColor = true;
        if (control is TabControl tabs)
        {
            tabs.DrawItem -= DrawDarkTab;
            tabs.DrawMode = dark ? TabDrawMode.OwnerDrawFixed : TabDrawMode.Normal;
            if (dark)
                tabs.DrawItem += DrawDarkTab;
        }
        if (control is ToolStrip menu)
            ColorMenu(menu, dark);
        foreach (Control child in control.Controls)
            ColorControls(child, dark);
    }

    private static void DrawDarkTab(object? sender, DrawItemEventArgs e)
    {
        if (sender is not TabControl tabs || e.Index < 0 || e.Index >= tabs.TabCount)
            return;
        bool selected = e.Index == tabs.SelectedIndex;
        using var background = new SolidBrush(selected ? DarkHighlight : DarkSurface);
        e.Graphics.FillRectangle(background, e.Bounds);
        TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, e.Bounds, DarkText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (selected && tabs.Focused)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(e.Bounds, -2, -2), DarkText, DarkHighlight);
    }

    private static void ColorMenu(ToolStrip menu, bool dark)
    {
        menu.Renderer = dark ? new ToolStripProfessionalRenderer(new DarkMenuColors()) : new ToolStripSystemRenderer();
        menu.BackColor = dark ? DarkSurface : SystemColors.Menu;
        menu.ForeColor = dark ? DarkText : SystemColors.MenuText;
        foreach (ToolStripItem item in menu.Items)
            ColorItem(item, dark);
    }

    private static void ColorItem(ToolStripItem item, bool dark)
    {
        item.BackColor = dark ? DarkSurface : SystemColors.Menu;
        item.ForeColor = dark ? DarkText : SystemColors.MenuText;
        if (item is ToolStripDropDownItem parent)
            foreach (ToolStripItem child in parent.DropDownItems)
                ColorItem(child, dark);
    }

    private static void ApplyTitleBar(Form form, bool dark)
    {
        if (!form.IsHandleCreated || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            return;
        const int immersiveDarkMode = 20;
        int mode = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(form.Handle, immersiveDarkMode, ref mode, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int bytes);

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin => DarkSurface;
        public override Color MenuStripGradientEnd => DarkSurface;
        public override Color ToolStripDropDownBackground => DarkSurface;
        public override Color MenuItemSelected => DarkHighlight;
        public override Color MenuItemSelectedGradientBegin => DarkHighlight;
        public override Color MenuItemSelectedGradientEnd => DarkHighlight;
        public override Color MenuItemPressedGradientBegin => DarkHighlight;
        public override Color MenuItemPressedGradientMiddle => DarkHighlight;
        public override Color MenuItemPressedGradientEnd => DarkHighlight;
        public override Color MenuItemBorder => DarkBorder;
        public override Color MenuBorder => DarkBorder;
        public override Color ImageMarginGradientBegin => DarkSurface;
        public override Color ImageMarginGradientMiddle => DarkSurface;
        public override Color ImageMarginGradientEnd => DarkSurface;
        public override Color SeparatorDark => DarkBorder;
        public override Color SeparatorLight => DarkSurface;
    }
}
