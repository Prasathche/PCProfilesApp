namespace PCProfilesApp;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		try
		{
#if ANDROID
			try { global::Android.Util.Log.Info("PCProfilesApp.App", "App ctor: initializing AppShell"); } catch { }
		#endif
			MainPage = new AppShell();
		}
		catch (System.Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"App ctor error: {ex}");
			throw;
		}
	}
}
