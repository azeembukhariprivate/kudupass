// "Type it in": KUDUPASS steps aside and types the user name, Tab, the password and Enter into the window that was in
// front before it, as if typed on the keyboard (each letter sent as itself, so any keyboard layout works).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace Kudupass.Views
{
    /// <summary>Types into the window behind KUDUPASS.</summary>
    public static class AutoType
    {
        /// <summary>Tab between the parts.</summary>
        public const char Tab = '\t';
        /// <summary>Enter at the end.</summary>
        public const char Enter = '\n';

        /// <summary>
        /// Minimises KUDUPASS, waits for the window behind to come forward and types the text into it. Returns the
        /// title of the window typed into, or null when there was none (KUDUPASS was the only window).
        /// </summary>
        public static async Task<string> Into(Window ours, string text)
        {
            var mine = new WindowInteropHelper(ours).Handle;
            ours.WindowState = WindowState.Minimized;
            await Task.Delay(450);
            var target = GetForegroundWindow();
            if (target == IntPtr.Zero || target == mine || BelongsToUs(target) || IsDesktop(target))
            {
                ours.WindowState = WindowState.Normal;
                return null;
            }
            await Task.Delay(100);
            if (GetForegroundWindow() != target) return null; // something else came forward: type nothing
            Send(text);
            return Title(target);
        }

        /// <summary>The keys for each character: letters as themselves, Tab and Enter as keys.</summary>
        internal static List<Input> Keys(string text)
        {
            var inputs = new List<Input>();
            foreach (var c in text)
            {
                if (c == '\r') continue;
                if (c == Tab || c == Enter)
                {
                    var vk = (ushort)(c == Tab ? 0x09 : 0x0D);
                    inputs.Add(Key(vk, '\0', 0));
                    inputs.Add(Key(vk, '\0', KeyUp));
                    continue;
                }
                inputs.Add(Key(0, c, Unicode));
                inputs.Add(Key(0, c, Unicode | KeyUp));
            }
            return inputs;
        }

        private static void Send(string text)
        {
            var inputs = Keys(text).ToArray();
            // A few at a time, so slow programs don't lose any.
            for (var i = 0; i < inputs.Length; i += 16)
            {
                var n = Math.Min(16, inputs.Length - i);
                var part = new Input[n];
                Array.Copy(inputs, i, part, 0, n);
                SendInput((uint)n, part, Marshal.SizeOf(typeof(Input)));
                System.Threading.Thread.Sleep(8);
            }
            Array.Clear(inputs, 0, inputs.Length);
        }

        /// <summary>The desktop and the taskbar: never typed into.</summary>
        private static bool IsDesktop(IntPtr window)
        {
            var sb = new StringBuilder(64);
            GetClassName(window, sb, sb.Capacity);
            var name = sb.ToString();
            return name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd";
        }

        private static bool BelongsToUs(IntPtr window)
        {
            GetWindowThreadProcessId(window, out var pid);
            return pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        private static string Title(IntPtr window)
        {
            var sb = new StringBuilder(256);
            GetWindowText(window, sb, sb.Capacity);
            return sb.ToString();
        }

        private static Input Key(ushort vk, char scan, uint flags) =>
            new Input { Type = 1, Union = new InputUnion { Keyboard = new KeyboardInput { Vk = vk, Scan = scan, Flags = flags } } };

        private const uint KeyUp = 0x0002, Unicode = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Input
        {
            public uint Type;
            public InputUnion Union;
        }

        /// <summary>The keyboard part, laid out as big as the mouse part (so the size Windows expects is right).</summary>
        [StructLayout(LayoutKind.Explicit)]
        internal struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MouseInput
        {
            public int X, Y;
            public uint Data, Flags, Time;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardInput
        {
            public ushort Vk;
            public char Scan;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int max);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
    }
}
