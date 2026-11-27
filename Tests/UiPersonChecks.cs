using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DVLD.Business;

namespace DVLD.Tests
{
    internal static partial class Program
    {
        private const string OlderBirthDate = "07/02/1943";

        private static void EditNewPerson(Form dialog, string key, string fixtureDirectory)
        {
            Click(dialog,"Save");
            Check(Walk(dialog).OfType<Label>().Any(label => label.Visible && label.Text.Contains("Enter a full name")),
                "People dialog displays inline validation");
            Input(dialog,"Full name").AppendText("QA Photo Example");
            Input(dialog,"National number").AppendText(key);
            var birth = Input(dialog,"Birth date");
            birth.AppendText("31/02/1943");
            Click(dialog,"Save");
            Check(Walk(dialog).OfType<Label>().Any(label => label.Visible && label.Text.Contains("valid birth date")),
                "An impossible date entered at the keyboard is rejected");
            birth.SelectAll();
            birth.Paste(DateTime.UtcNow.Date.AddDays(1).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
            Click(dialog,"Save");
            Check(Walk(dialog).OfType<Label>().Any(label => label.Visible && label.Text.Contains("valid birth date")),
                "A pasted future date is rejected");
            birth.SelectAll();
            birth.Paste(OlderBirthDate);
            Check(birth.Text==OlderBirthDate,"The birth-date editor accepts pasted dd/MM/yyyy");
            VerifyCalendar(dialog);
            var nationality=Nationality(dialog);
            Check(nationality.Text=="Jordan","New records default to Jordan");
            nationality.AppendTextForTest("NP");
            ChooseThroughNativeDialog(dialog,Path.Combine(fixtureDirectory,"red.png"));
            Check(PhotoColor(dialog)==Color.Crimson.ToArgb(),"Selected photo is in front of initials and visible immediately");
            try
            {
                LoadPhoto(dialog,Path.Combine(fixtureDirectory,"corrupt.png"));
                throw new InvalidOperationException("Corrupt photo was accepted.");
            }
            catch (BusinessException)
            {
                Check(PhotoColor(dialog)==Color.Crimson.ToArgb(),"Corrupt photo leaves the previously selected preview intact");
            }
            Check(!Walk(dialog).OfType<Label>().Any(label => label.Visible && label.Text.Contains("Enter a valid birth date")),
                "Correcting the birth date clears old validation feedback");
            var remove = Walk(dialog).OfType<Button>().Single(button => button.Text.Replace("&", "")=="Remove photo");
            Check(remove.Visible && dialog.RectangleToScreen(dialog.ClientRectangle).Contains(remove.RectangleToScreen(remove.ClientRectangle)),
                "Photo removal is visible after choosing a photo");
            Capture(dialog,"add-person");
            var originalSize=dialog.Size;
            dialog.Size=new Size(680,405);
            dialog.PerformLayout();
            Check(Walk(dialog).OfType<Button>().Where(button=>button.Text.Replace("&","") is "Save" or "Cancel")
                .Count(button=>button.Visible && dialog.RectangleToScreen(dialog.ClientRectangle).Contains(button.RectangleToScreen(button.ClientRectangle)))==2,
                "Save and Cancel stay within the compact dialog");
            dialog.Size=originalSize;
            Click(dialog,"Save");
        }

        private static void VerifyCalendar(Form dialog)
        {
            Click(dialog, "Calendar");
            var dateInput = Walk(dialog).Single(control => control.GetType().Name == "BirthDateInput");
            var popup = (ToolStripDropDown)dateInput.GetType().GetField("calendarPopup", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dateInput);
            if (popup?.Items[0] is not ToolStripControlHost host || host.Control is not MonthCalendar calendar)
                throw new InvalidOperationException("The native calendar did not open.");
            Check(popup.Visible && calendar.SelectionStart == new DateTime(1943,2,7),
                "The calendar opens at the birth date entered in the text field");
            var selected = new DateTime(1943,2,8);
            typeof(MonthCalendar).GetMethod("OnDateSelected", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(calendar,new object[]{new DateRangeEventArgs(selected,selected)});
            var birth = Input(dialog,"Birth date");
            Check(birth.Text=="08/02/1943","A calendar selection updates the birth-date field");
            birth.SelectAll();
            birth.Paste(OlderBirthDate);
        }

        private static ComboBox Nationality(Form dialog) =>
            Walk(dialog).OfType<ComboBox>().Single(box=>box.AccessibleName=="Nationality");

        private static void AppendTextForTest(this ComboBox combo,string value)
        {
            combo.Focus();
            combo.SelectAll();
            combo.SelectedText=value;
        }

        private static void LoadPhoto(Form dialog,string path)
        {
            var editor=Walk(dialog).Single(control=>control.AccessibleName=="Profile photo editor");
            try { editor.GetType().GetMethod("LoadFile").Invoke(editor,new object[]{path}); }
            catch (TargetInvocationException error) when (error.InnerException is BusinessException failure) { throw failure; }
        }

        private static int? PhotoColor(Form dialog)
        {
            var photo=Walk(dialog).OfType<PictureBox>().Single(control=>control.AccessibleName=="Profile photo");
            if (!photo.Visible) return null;
            if (photo.Parent.Controls.GetChildIndex(photo)!=0 ||
                photo.Parent.Controls.OfType<Label>().Any(label=>label.Visible))
                throw new InvalidOperationException("The profile image is covered by the initials placeholder.");
            return (photo.Image as Bitmap)?.GetPixel(5,5).ToArgb();
        }

        private static void CreatePhotoFixtures(string directory)
        {
            Directory.CreateDirectory(directory);
            foreach (var (name,color) in new[] { ("red",Color.Crimson),("green",Color.SeaGreen) })
            {
                using var bitmap=new Bitmap(48,48);
                using var graphics=Graphics.FromImage(bitmap);
                graphics.Clear(color);
                bitmap.Save(Path.Combine(directory,name+".png"),ImageFormat.Png);
            }
            File.WriteAllBytes(Path.Combine(directory,"corrupt.png"),new byte[]{137,80,78,71,13,10,26,10,0,10});
        }

        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window,IntPtr dc,uint flags);

        private static void Capture(Form form,string filename)
        {
            string path=Environment.GetEnvironmentVariable("DVLD_TEST_CAPTURES");
            if (string.IsNullOrWhiteSpace(path)) return;
            Directory.CreateDirectory(path);
            form.Refresh();
            using var bitmap=new Bitmap(form.Width,form.Height);
            using var graphics=Graphics.FromImage(bitmap);
            IntPtr dc=graphics.GetHdc();
            try
            {
                if (!PrintWindow(form.Handle,dc,2)) throw new InvalidOperationException("Windows could not capture the person dialog.");
            }
            finally { graphics.ReleaseHdc(dc); }
            bitmap.Save(Path.Combine(path,filename+".png"),ImageFormat.Png);
            Console.WriteLine($"CAPTURE {filename} at {form.DeviceDpi} DPI, {form.Width} × {form.Height}");
        }
    }
}
