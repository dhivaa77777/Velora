// Velora (native) - INativePage.cs: one section of the app (Gallery, Activity, and more to come), each built the
// same way so the shell (MainWindow.cs) can hold a row of them and swap between them.
using System.Threading.Tasks;
using System.Windows;

namespace VeloraNative
{
    public interface INativePage
    {
        string NavLabel { get; }
        FrameworkElement Root { get; }

        /// <summary>Called the first time this page is shown, and on its own "Refresh" (every page gets one).
        /// A page decides for itself whether a repeat call should reload anything.</summary>
        Task OnShowAsync();
    }
}
