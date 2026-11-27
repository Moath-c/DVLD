using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

namespace DVLD.Tests
{
    internal static partial class Program
    {
        private static Exception uiFailure;

        private static void VerifyUi(string executable)
        {
            Environment.SetEnvironmentVariable("DVLD_CONNECTION_STRING",connection);
            var app=Assembly.LoadFrom(executable);
            int state=0;
            string uiKey="QA-UI-"+Guid.NewGuid().ToString("N").Substring(0,8);
            string fixtures=Path.Combine(Path.GetTempPath(),"DVLD quality "+Guid.NewGuid().ToString("N"));
            CreatePhotoFixtures(fixtures);
            Environment.SetEnvironmentVariable("DVLD_THEME_FILE",Path.Combine(fixtures,"theme.txt"));
            using var timer=new Timer { Interval=200 };
            timer.Tick+=(_,_) =>
            {
                timer.Stop();
                try
                {
                    var open=Application.OpenForms.Cast<Form>().LastOrDefault(form=>form.Visible);
                    if (open==null) { timer.Start(); return; }
                    if (state==0)
                    {
                        Check(open.Text=="DVLD | Sign in","Release entry point opens the actual WinForms sign-in window");
                        Check(Walk(open).OfType<CheckBox>().Any(box=>box.Text.Contains("Remember me")&&!box.Enabled),"Remember Me is disabled");
                        Input(open,"Username").Text=username;
                        Input(open,"Password").Text=NewPassword();
                        Click(open,"Sign in");
                        Check(Walk(open).OfType<Label>().Any(label=>label.Visible&&label.Text.Contains("Invalid username")),"Actual login form displays invalid-credential feedback");
                        Input(open,"Password").Text=password;
                        state=1;
                        Click(open,"Sign in");
                    }
                    else if (state==1)
                    {
                        Check(open.Text.Contains("Management System"),"Authenticated Release UI opens the workspace");
                        foreach (string screen in new[]{"People","Users","Applications","Tests","Drivers","Local licenses",
                            "International licenses","Detained licenses","Reports and activity","Settings","Dashboard"})
                        {
                            Click(open,screen);
                            if (!Walk(open).OfType<Label>().Any(label=>label.Visible && label.Text==screen))
                                throw new InvalidOperationException("Could not open "+screen);
                            if (screen!="Dashboard") Capture(open,"review-"+screen.ToLowerInvariant().Replace(' ','-'));
                        }
                        Check(true,"All eleven existing sidebar destinations open against SQL-backed data");
                        VerifyContrast(open,false);
                        Check(Walk(open).Any(control=>control.AccessibleName=="Test outcomes"),"Dashboard renders real outcome chart");
                        Capture(open,"dashboard-light");
                        Click(open,"Settings");
                        state=5;
                        Click(open,"Switch to dark");
                    }
                    else if (state==5)
                    {
                        Check(Walk(open).OfType<Label>().Any(label=>label.Visible && label.Text.Contains("uses the Dark theme")),
                            "Theme applies immediately and returns to Settings");
                        VerifyContrast(open,true);
                        Click(open,"Dashboard");
                        Capture(open,"dashboard-dark");
                        Check(Walk(open).OfType<DataGridView>().Any(view=>view.Rows.Cast<DataGridViewRow>()
                            .Any(row=>Convert.ToString(row.Cells[1].Value)=="QA Applicant")),
                            "Dashboard renders an upcoming appointment from SQL");
                        var fullSize=open.Size;
                        open.Size=new Size(900,690);
                        Capture(open,"dashboard-compact");
                        open.Size=fullSize;
                        VerifyPagedSorting(open);
                        Click(open,"Reports and activity");
                        Capture(open,"reports-dark");
                        Click(open,"People");
                        SearchNow(open,"QA-PAGE");
                        var size=Walk(open).OfType<ComboBox>().Single(box=>box.Visible&&box.AccessibleName=="Page size");
                        size.SelectedItem="10 rows";
                        var records=Walk(open).OfType<DataGridView>().Single(grid=>grid.Visible);
                        Check(records.Rows.Count==10 && Convert.ToString(records.Rows[0].Cells[1].Value)=="QA Page 00",
                            "Changing page size preserves the People search");
                        Click(open,"Next");
                        Check(records.Rows.Count==10 && Convert.ToString(records.Rows[0].Cells[1].Value)=="QA Page 10",
                            "Next page preserves visible sort and search");
                        Click(open,"Previous");
                        Check(Convert.ToString(records.Rows[0].Cells[1].Value)=="QA Page 00",
                            "Previous page returns to the searched result range");
                        SearchNow(open,"");
                        Capture(open,"people-dark");
                        state=2;
                        timer.Start();
                        Click(open,"Add person");
                        if (uiFailure!=null) return;
                        SearchNow(open,uiKey);
                        var grid=Walk(open).OfType<DataGridView>().First(grid=>grid.Visible);
                        Check(grid.Rows.Count==1,"A person created through the actual UI is searchable immediately");
                        state=3;
                        timer.Start();
                        Click(open,"Sign out");
                    }
                    else if (state==2)
                    {
                        Check(open.Text=="Add person","People module opens the existing edit dialog shell");
                        EditNewPerson(open,uiKey,fixtures);
                        return;
                    }
                    else if (state==3)
                    {
                        Check(open.Text=="Confirm action","Sign-out asks for confirmation");
                        state=4;
                        Click(open,"Confirm");
                        return;
                    }
                    else
                    {
                        Check(open.Text=="DVLD | Sign in","Signing out returns to the real login screen");
                        open.Close();
                        return;
                    }
                    timer.Start();
                }
                catch (Exception failure)
                {
                    uiFailure??=failure;
                    foreach (var open in Application.OpenForms.Cast<Form>().Reverse().ToArray()) open.Close();
                }
            };

            RunWithUiTimer(app,timer);
            if (uiFailure!=null) ExceptionDispatchInfo.Capture(uiFailure).Throw();
            Check(state==4,"Real entry point closed after login, navigation, persistence and logout smoke checks");
            using var process=Process.Start(new ProcessStartInfo
            {
                FileName=Assembly.GetExecutingAssembly().Location, Arguments="--verify-restart \""+executable+"\"",
                UseShellExecute=false, RedirectStandardInput=true, RedirectStandardError=true, CreateNoWindow=true
            });
            process.StandardInput.WriteLine(username);
            process.StandardInput.WriteLine(password);
            process.StandardInput.WriteLine(uiKey);
            process.StandardInput.WriteLine(fixtures);
            process.StandardInput.Close();
            if (!process.WaitForExit(45000))
            {
                process.Kill();
                throw new InvalidOperationException("Restart verification timed out.");
            }
            if (process.ExitCode!=0) throw new InvalidOperationException("Restart verification failed. "+process.StandardError.ReadToEnd());
            Check(true,"Birth date, nationality, and photo reload in a new WinForms process; photo replacement and removal persist");
        }

        private static void VerifyRestart(string executable,string name,string secret,string key,string fixtures)
        {
            var app=Assembly.LoadFrom(executable);
            bool found=false;
            bool submitted=false;
            int edit=0;
            using var timer=new Timer { Interval=200 };
            timer.Tick+=(_,_) =>
            {
                timer.Stop();
                var form=Application.OpenForms.Cast<Form>().Last(item=>item.Visible);
                try
                {
                    if (form.Text=="DVLD | Sign in")
                    {
                        if (submitted) throw new InvalidOperationException("Restart sign-in failed.");
                        submitted=true;
                        Input(form,"Username").Text=name;
                        Input(form,"Password").Text=secret;
                        Click(form,"Sign in");
                        timer.Start();
                        return;
                    }
                    if (form.Text=="Edit person")
                    {
                        Check(Input(form,"Birth date").Text==OlderBirthDate && Nationality(form).Text=="Nepal",
                            "Reopening preserves the older birth date and non-default nationality");
                        if (edit==1)
                        {
                            Check(PhotoColor(form)==Color.Crimson.ToArgb(),"Uploaded photo is retrieved after process restart");
                            LoadPhoto(form,Path.Combine(fixtures,"green.png"));
                            Check(PhotoColor(form)==Color.SeaGreen.ToArgb(),"Replacement is visible before saving");
                            Capture(form,"edit-person");
                            Click(form,"Save");
                        }
                        else if (edit==2)
                        {
                            Check(PhotoColor(form)==Color.SeaGreen.ToArgb(),"Replacement photo reloads from SQL");
                            Click(form,"Remove photo");
                            Check(PhotoColor(form)==null,"Removing a photo immediately restores initials");
                            Click(form,"Save");
                        }
                        else
                        {
                            Check(PhotoColor(form)==null,"Removed photo remains absent after reloading the record");
                            Click(form,"Cancel");
                        }
                        return;
                    }
                    Click(form,"People");
                    Check(ThemeValue<bool>(form,"Dark"),"Local Dark preference survives WinForms process restart");
                    SearchNow(form,key);
                    found=Walk(form).OfType<DataGridView>().First(grid=>grid.Visible).Rows.Count==1;
                    for (edit=1; edit<=3; edit++)
                    {
                        timer.Start();
                        Click(form,"Edit person");
                        if (uiFailure!=null) break;
                    }
                    if (!form.IsDisposed) form.Close();
                }
                catch (Exception failure)
                {
                    uiFailure??=failure;
                    foreach (var open in Application.OpenForms.Cast<Form>().Reverse().ToArray())
                    {
                        open.DialogResult=DialogResult.Cancel;
                        open.Close();
                    }
                }
            };
            RunWithUiTimer(app,timer);
            if (uiFailure!=null) ExceptionDispatchInfo.Capture(uiFailure).Throw();
            if (!found) throw new InvalidOperationException("Persisted UI record was missing after restart.");
        }

        private static void RunWithUiTimer(Assembly app,Timer timer)
        {
            // A WinForms timer creates a hidden window. Start it after the real entry point
            // configures text rendering and creates its first window.
            using var stop=new CancellationTokenSource();
            var starter=Task.Run(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var forms=Application.OpenForms;
                    if (forms.Count>0 && forms[0].IsHandleCreated)
                    {
                        forms[0].BeginInvoke(new Action(timer.Start));
                        return;
                    }
                    if (stop.Token.WaitHandle.WaitOne(25)) return;
                }
            });
            try { app.EntryPoint.Invoke(null,new object[]{Array.Empty<string>()}); }
            finally
            {
                stop.Cancel();
                starter.GetAwaiter().GetResult();
            }
        }

        private static IEnumerable<Control> Walk(Control root) =>
            new[]{root}.Concat(root.Controls.OfType<Control>().SelectMany(Walk));
        private static TextBox Input(Form root,string label) =>
            Walk(root).OfType<TextBox>().Single(box=>box.AccessibleName==label);
        private static void SearchNow(Form form,string term)
        {
            var search=Walk(form).OfType<TextBox>().First(box=>box.Visible&&box.AccessibleName?.StartsWith("Search")==true);
            search.Text=term;
            typeof(Control).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(search,new object[]{new KeyEventArgs(Keys.Enter)});
        }

        private static T ThemeValue<T>(Form form,string property) =>
            (T)form.GetType().Assembly.GetType("DVLD.Presentation.Controls.Theme",true).GetProperty(property).GetValue(null);

        private static void VerifyContrast(Form form,bool dark)
        {
            static double Channel(byte value)
            {
                double srgb=value/255d;
                return srgb<=0.04045?srgb/12.92:Math.Pow((srgb+0.055)/1.055,2.4);
            }
            static double Lightness(Color value)=>0.2126*Channel(value.R)+0.7152*Channel(value.G)+0.0722*Channel(value.B);
            static double Ratio(Color a,Color b)=>
                (Math.Max(Lightness(a),Lightness(b))+0.05)/(Math.Min(Lightness(a),Lightness(b))+0.05);
            bool Passes(string foreground,string background)=>
                Ratio(ThemeValue<Color>(form,foreground),ThemeValue<Color>(form,background))>=4.5;
            Check(ThemeValue<bool>(form,"Dark")==dark && Passes("Ink","Surface") && Passes("Muted","Canvas") &&
                Passes("OnAccent","Accent"),$"{(dark?"Dark":"Light")} palette meets 4.5:1 for primary text and actions");
        }
        private static void Click(Form root,string text)
        {
            var matches=Walk(root).OfType<Button>().Where(button=>button.Text.Replace("&","")==text).ToArray();
            var button=matches.FirstOrDefault(item=>item.Visible&&item.Enabled);
            if (button==null)
                throw new InvalidOperationException($"Button '{text}' unavailable in '{root.Text}' (matching controls: {matches.Length}).");
            button.PerformClick();
        }
    }
}
