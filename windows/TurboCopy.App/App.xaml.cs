using System.IO;
using System.Windows;

namespace TurboCopy.App;

public partial class App : Application
{
    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteCrash(e.ExceptionObject);
        DispatcherUnhandledException += (_, e) => WriteCrash(e.Exception);
    }

    private static void WriteCrash(object error)
    {
        try
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "TurboCopy-crash.log"), error.ToString());
        }
        catch (Exception)
        {
        }
    }
}
