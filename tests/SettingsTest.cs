using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

class SettingsTest {
    [STAThread] static void Main(){
        RegressionTests.Run();
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".txt");
        try {
            File.WriteAllLines(file,new[]{"default=65","transitionMs=450"});
            var prefs=new Levels(file);
            if(!prefs.Automatic)throw new Exception("Expected automatic mode for old settings.");
            prefs.Set("Example",35);
            foreach(bool enabled in new[]{false,true}){
                using(var form=new MixerWindow(prefs,false,false)){
                    var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    var toggle=(CheckBox)typeof(MixerWindow).GetField("auto",flags).GetValue(form);
                    if(toggle.Checked!=prefs.Automatic)throw new Exception("Incorrect switch state.");
                    toggle.Checked=enabled;
                }
                prefs=new Levels(file);
                if(prefs.Automatic!=enabled || prefs.Default!=65 || prefs.TransitionMs!=450 || prefs.Get("Example")!=35)
                    throw new Exception("Preference did not survive reload.");
                using(var reopened=new MixerWindow(prefs,true,false)){
                    var flag=BindingFlags.Instance|BindingFlags.NonPublic;
                    if(((CheckBox)typeof(MixerWindow).GetField("auto",flag).GetValue(reopened)).Checked!=enabled)
                        throw new Exception("Restart state did not match.");
                }
            }
            Console.WriteLine("Passed: legacy settings, Automatic volume off and on, saved levels and duration.");
        } finally {File.Delete(file);}
    }
}
