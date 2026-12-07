// Where KUDUPASS starts: the command line (a password file to open, the self-test) and the main window.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Kudupass.Core;
using Kudupass.Views;

namespace Kudupass
{
    public static class Program
    {
        /// <summary>
        /// KUDUPASS.exe                       open (the last password file, or the welcome page)
        /// KUDUPASS.exe "D:\Passwords.kudupass"   open that file (also when it's double-clicked)
        /// KUDUPASS.exe --self-test           automated checks for the build
        /// KUDUPASS.exe --generate [options]   new passwords for scripts, no window (Core/Commands.cs)
        /// </summary>
        [STAThread]
        public static int Main(string[] args)
        {
            Portable.Start(); // a portable copy keeps everything next to itself
            // Commands for scripts (--generate): no window, and no password file opened.
            if (Commands.IsScript(args)) return Commands.Run(args);
            try
            {
                Sodium.Init();
            }
            catch (Exception ex)
            {
                MessageBox.Show("KUDUPASS can't start: its encryption part (libsodium) couldn't be loaded.\n\n" + ex.Message, "KUDUPASS", MessageBoxButton.OK, MessageBoxImage.Error);
                return 2;
            }
            var app = new App();
            if (args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase))) return app.RunSelfTest();
            var file = args.FirstOrDefault(a => a.EndsWith(VaultFile.Extension, StringComparison.OrdinalIgnoreCase) && File.Exists(a));
            return app.Run(file);
        }
    }

    public sealed class App : Application
    {
        /// <summary>Starts the app, opening the file given (or the last one).</summary>
        public int Run(string file)
        {
            Startup += (s, e) =>
            {
                Init();
                var main = new MainWindow();
                MainWindow = main;
                main.Show();
                main.ShowStart(file);
            };
            Exit += (s, e) => SecretClipboard.ClearIfStillOurs();
            return Run();
        }

        /// <summary>Runs the self-test instead of the app, and returns its result as the exit code.</summary>
        public int RunSelfTest()
        {
            var code = 1;
            Startup += (s, e) =>
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                DispatcherUnhandledException += OnUnhandledException;
                code = SelfTest.Run();
                Shutdown(code);
            };
            Run();
            return code;
        }

        /// <summary>
        /// What both ways of starting need: closing with the last window, the theme, the language and the error
        /// handler.
        /// </summary>
        internal void Init()
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            DispatcherUnhandledException += OnUnhandledException;
            SafetyNet.Install(); // says so if an error behind the window closes the app
            LangUi.Start(); // the app in the chosen language
            ThemeManager.Init(Settings.Theme);
            ThemeManager.WatchSystem();
        }

        /// <summary>
        /// Shows an error that wasn't expected instead of closing the app (the self-test keeps it as a failure).
        /// </summary>
        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            if (SelfTest.Running)
            {
                SelfTest.Errors.Add(e.Exception.ToString());
                e.Handled = true;
                return;
            }
            Dialogs.Error(MainWindow?.IsVisible == true ? MainWindow : null, Lang.T("Something went wrong:") + "\n\n" + e.Exception.Message);
            e.Handled = true;
        }
    }
}
