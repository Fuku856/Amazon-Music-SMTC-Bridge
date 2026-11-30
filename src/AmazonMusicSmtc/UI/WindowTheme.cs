using System.Runtime.InteropServices;

namespace AmazonMusicSmtc.UI;

internal static class WindowTheme
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwcpRound = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    /// <summary>
    /// Darkens the standard title bar instead of drawing a custom one, so Windows
    /// keeps handling resizing, Snap Layouts, the window menu and DPI scaling.
    /// Windows 10 2004+ gets the system dark title bar; Windows 11 additionally
    /// takes the exact theme colours. Attributes an OS does not know simply fail,
    /// so each call is best effort.
    /// </summary>
    public static void Apply(IntPtr handle)
    {
        var dark = 1;
        if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeLegacy, ref dark, sizeof(int));

        var rounded = DwmwcpRound;
        DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref rounded, sizeof(int));

        SetColor(handle, DwmwaBorderColor, Theme.Border);
        SetColor(handle, DwmwaCaptionColor, Theme.Background);
        SetColor(handle, DwmwaTextColor, Theme.Text);
    }

    private static void SetColor(IntPtr handle, int attribute, Color color)
    {
        // COLORREF is 0x00BBGGRR.
        var colorRef = color.R | color.G << 8 | color.B << 16;
        DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(int));
    }

    public static void ApplyDarkScrollBars(IntPtr handle) =>
        SetWindowTheme(handle, "DarkMode_Explorer", null);
}
