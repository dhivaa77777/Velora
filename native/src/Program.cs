// Velora (native) - Program.cs: the entry point. run-native.ps1 compiles this folder in memory, exactly the way
// Velora itself compiles core\*.cs (see tools\test-core.ps1 and scripts\Velora.ps1), then calls Program.Run().
//
// Milestone 1's first real try found a hard lesson: an exception thrown inside an "async void" handler (a button
// click, a Loaded event) is NOT caught by a plain try/catch around Application.Run - by default WPF lets it kill
// the whole process, with no window, no message, nothing. Everything below exists so that can never happen again:
// every corner this app has is logged to a plain text file beside it, and the window always says what went wrong
// instead of vanishing.
using System;
using System.IO;

namespace VeloraNative
{
    public static class Program
    {
        public static readonly string LogPath = Path.Combine(Path.GetTempPath(), "velora-native-error.log");

        public static void LogError(string where, Exception ex)
        {
            try
            {
                File.AppendAllText(LogPath, DateTime.Now + "  " + where + ": " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { /* logging itself must never throw */ }
        }

        public static int Run()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                LogError("AppDomain (non-UI thread)", e.ExceptionObject as Exception ?? new Exception("unknown"));
            };
            try
            {
                System.Windows.Application app = new System.Windows.Application();
                app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    LogError("UI thread", e.Exception);
                    try
                    {
                        System.Windows.MessageBox.Show("Something went wrong and was logged, but Velora (native) is staying open:\n\n"
                            + e.Exception.Message, "Velora", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    }
                    catch { /* even the message box failed - still do not let this crash the app */ }
                    e.Handled = true;      // the one line that stops WPF's default "no handler = kill the process"
                };
                MainWindow window = new MainWindow();
                app.Run(window);
                return 0;
            }
            catch (Exception ex)
            {
                LogError("startup", ex);
                try
                {
                    System.Windows.Forms.MessageBox.Show("Velora (native) could not start:\n\n" + ex.Message, "Velora",
                        System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
                }
                catch { /* even the error box failed - nothing more to do here */ }
                return 1;
            }
        }
    }
}
