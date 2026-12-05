namespace FullScreenButtonNameRepro;

public class App : Application
{
	// A wide window keeps the CommandBar from dropping transport buttons into its overflow menu.
	protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage()) { Width = 1280, Height = 800 };
}
