using System.Diagnostics;

namespace Client.Utils;

public static class BrowserHelper
{
    public static void OpenDefaultBrowser(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var link) ||
            (link.Scheme != Uri.UriSchemeHttps && link.Scheme != Uri.UriSchemeHttp)) return;

        try
        {
            Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            CMain.SaveError(ex.Message);
        }
    }
}
