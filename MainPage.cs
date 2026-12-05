using CommunityToolkit.Maui.Views;

namespace FullScreenButtonNameRepro;

public class MainPage : ContentPage
{
	public MainPage()
	{
		BackgroundColor = Colors.White;

		Player = new MediaElement
		{
			ShouldShowPlaybackControls = true,
			HeightRequest = 405,
			HorizontalOptions = LayoutOptions.Fill
		};

		var instructions = new Label
		{
			Text = "Turn on Narrator (Ctrl+Win+Enter), click the video, press Tab to reach the transport buttons and move to the rightmost one (full screen). Narrator says only \"app bar button\".",
			TextColor = Colors.Black
		};

		var runWindowFullScreenButton = new Button { Text = "Run the window full screen, as a kiosk app does" };
		runWindowFullScreenButton.Clicked += OnRunWindowFullScreenClicked;

		Content = new VerticalStackLayout { Padding = 30, Spacing = 12, Children = { instructions, Player, runWindowFullScreenButton } };

		Loaded += OnLoaded;
	}

	public MediaElement Player { get; }

	void OnRunWindowFullScreenClicked(object? sender, EventArgs e)
	{
		var appWindow = ((Microsoft.UI.Xaml.Window)Window.Handler!.PlatformView!).AppWindow;
		var isFullScreen = appWindow.Presenter.Kind is Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen;
		appWindow.SetPresenter(isFullScreen ? Microsoft.UI.Windowing.AppWindowPresenterKind.Default : Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen);
	}

	async void OnLoaded(object? sender, EventArgs e)
	{
		Loaded -= OnLoaded;

		if (SelfTest.IsRequested)
		{
			await SelfTest.RunAndExitAsync(this);
		}
	}
}
