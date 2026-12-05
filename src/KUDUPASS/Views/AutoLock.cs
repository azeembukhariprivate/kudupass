// Locking by itself: after the minutes chosen without using the PC, when Windows is locked or the user switches, and
// before the PC sleeps.
using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Kudupass.Core;
using Microsoft.Win32;

namespace Kudupass.Views
{
    /// <summary>Calls back when it's time to lock.</summary>
    public sealed class AutoLock : IDisposable
    {
        private readonly Action _lock;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        /// <summary>The windows' thread (Windows' events can come on another).</summary>
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

        /// <summary>Starts watching.</summary>
        public AutoLock(Action lockNow)
        {
            _lock = lockNow;
            _timer.Tick += (s, e) =>
            {
                if (Settings.LockMinutes > 0 && IdleFor() >= TimeSpan.FromMinutes(Settings.LockMinutes)) _lock();
            };
            _timer.Start();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPower;
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect ||
                e.Reason == SessionSwitchReason.RemoteDisconnect || e.Reason == SessionSwitchReason.SessionLogoff)
                _dispatcher.BeginInvoke(_lock);
        }

        private void OnPower(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) _dispatcher.Invoke(_lock);
        }

        /// <summary>How long since the keyboard or mouse was last used, on the whole PC.</summary>
        public static TimeSpan IdleFor()
        {
            var info = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time));
        }

        /// <summary>Stops watching.</summary>
        public void Dispose()
        {
            _timer.Stop();
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPower;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput
        {
            public uint Size;
            public uint Time;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LastInput info);
    }
}
