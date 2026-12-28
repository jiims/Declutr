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
            bool first, again; string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            using (new Mutex(true, "Local\\" + App.Name + "-one-window", out first))
            {
                if (!first) { MessageBox.Show(App.Name + " is already open.", App.Name); return; }
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    MessageBox.Show("Something went wrong, so " + App.Name + " has to close. Your choices are saved.\n\n" + e.Exception.Message, App.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                    e.Handled = true; app.Shutdown(1);
                };
                string data = DataFolder(); var w = new MainWindow(data, args.Length > 0 && Directory.Exists(args[0]) ? args[0] : null);
                w.StartUpdates(new Updater(exe, data)); app.Run(w); again = w.Restart;
            }
            if (again) System.Diagnostics.Process.Start(exe);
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
