using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

namespace DVLD.Tests
{
    internal static partial class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDlgItem(IntPtr window, int id);

        private static void ChooseThroughNativeDialog(Form editor, string filename)
        {
            uint currentProcess = (uint)Process.GetCurrentProcess().Id;
            var picker = Task.Run(() =>
            {
                var until = Stopwatch.StartNew();
                IntPtr dialog = IntPtr.Zero;
                while (until.Elapsed < TimeSpan.FromSeconds(8))
                {
                    dialog = FindWindow("#32770", "Choose a profile photo");
                    if (dialog != IntPtr.Zero)
                    {
                        GetWindowThreadProcessId(dialog, out uint owner);
                        if (owner == currentProcess) break;
                        dialog = IntPtr.Zero;
                    }
                    Thread.Sleep(30);
                }
                if (dialog == IntPtr.Zero) throw new InvalidOperationException("The native photo picker did not open.");
                try
                {
                    var native = AutomationElement.FromHandle(dialog);
                    var filenameCondition = new AndCondition(
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                        new OrCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "1148"),
                            new PropertyCondition(AutomationElement.NameProperty, "File name:")));
                    AutomationElement file = null;
                    while (until.Elapsed < TimeSpan.FromSeconds(8) &&
                        (file = native.FindFirst(TreeScope.Descendants, filenameCondition)) == null)
                        Thread.Sleep(50);
                    if (file == null) throw new InvalidOperationException("The native photo picker filename editor was unavailable.");
                    ((ValuePattern)file.GetCurrentPattern(ValuePattern.Pattern)).SetValue(filename);
                    var open = GetDlgItem(dialog, 1);
                    if (open != IntPtr.Zero)
                        PostMessage(open, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK, including native split buttons
                    else
                        PostMessage(dialog, 0x0111, new IntPtr(1), IntPtr.Zero); // WM_COMMAND / IDOK
                }
                catch
                {
                    PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    throw;
                }
            });
            Click(editor, "Choose photo");
            picker.GetAwaiter().GetResult();
        }
    }
}
