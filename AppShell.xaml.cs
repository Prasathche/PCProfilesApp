namespace PCProfilesApp;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
#if ANDROID
		try { global::Android.Util.Log.Info("PCProfilesApp.AppShell", "AppShell ctor: InitializeComponent complete"); } catch { }
#endif
		// Register route for ProfilePage so Shell navigation can be used
		Routing.RegisterRoute("profile", typeof(ProfilePage));
	}
}
