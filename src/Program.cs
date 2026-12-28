using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace Declutr
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (new Mutex(true, "Local\\" + App.Name + "-one-window", out first))
            {
                if (!first) { MessageBox.Show(App.Name + " is already open.", App.Name); return; }
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    MessageBox.Show("Something went wrong, so " + App.Name + " has to close. Your choices are saved.\n\n" + e.Exception.Message, App.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                    e.Handled = true; app.Shutdown(1);
                };
                app.Run(new MainWindow(DataFolder(), args.Length > 0 && Directory.Exists(args[0]) ? args[0] : null));
            }
        }

        /// <summary>Next to the app when that folder can be written to, so the whole thing can be moved or deleted in one go.</summary>
        static string DataFolder()
        {
            string beside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
            try { Directory.CreateDirectory(beside); string t = Path.Combine(beside, "write-test"); File.WriteAllText(t, ""); File.Delete(t); return beside; }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), App.Name);
        }
    }
}
