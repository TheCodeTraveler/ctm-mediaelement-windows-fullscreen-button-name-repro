namespace FullScreenButtonNameRepro;

public class App : Application
{
	// A wide window keeps MediaTransportControls from collapsing transport buttons by their DropoutOrder.
	protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage()) { Width = 1280, Height = 800 };
}
