using CommunityToolkit.Maui;

namespace FullScreenButtonNameRepro;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
		.UseMauiApp<App>()
		.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: false)
		.Build();
}
