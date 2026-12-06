namespace SteamVRTools.TrackingCheck;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new TrackingCheckForm());
    }
}
