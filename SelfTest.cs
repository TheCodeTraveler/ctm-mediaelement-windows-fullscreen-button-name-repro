using System.Globalization;
using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WinAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WinToolTipService = Microsoft.UI.Xaml.Controls.ToolTipService;

namespace FullScreenButtonNameRepro;

// Clicks the real full-screen button through its automation peer (like a keyboard or screen reader does) and records what
// assistive technology can read before the first click, in full screen and after the second click.
static class SelfTest
{
	const string fullWindowButtonName = "FullWindowButton";
	const string playPauseButtonName = "PlayPauseButton";
	const string noToolTip = "(none)";
	static readonly TimeSpan templateTimeout = TimeSpan.FromSeconds(15);
	static readonly TimeSpan stateChangeTimeout = TimeSpan.FromSeconds(10);
	static readonly TimeSpan handshakeTimeout = TimeSpan.FromSeconds(60);
	static readonly JsonSerializerOptions jsonOptions = new() { WriteIndented = true };

	public static string? Scenario => Environment.GetEnvironmentVariable("REPRO_SCENARIO");

	public static bool IsRequested => !string.IsNullOrEmpty(Scenario);

	static string ResultsDirectory => Environment.GetEnvironmentVariable("REPRO_RESULTS_DIR") ?? AppContext.BaseDirectory;

	public static async Task RunAndExitAsync(MainPage page)
	{
		AppWindow? appWindow = null;
		try
		{
			appWindow = ((Microsoft.UI.Xaml.Window)page.Window.Handler!.PlatformView!).AppWindow;
			await RunAsync(page, appWindow);
			Environment.Exit(0);
		}
		catch (Exception exception)
		{
			Directory.CreateDirectory(ResultsDirectory);
			File.WriteAllText(Path.Combine(ResultsDirectory, "error.txt"), $"REPRO_ERROR scenario={Scenario} {exception}");
			Environment.Exit(1);
		}
		finally
		{
			appWindow?.SetPresenter(AppWindowPresenterKind.Default);
		}
	}

	static async Task RunAsync(MainPage page, AppWindow appWindow)
	{
		var scenario = Scenario ?? throw new InvalidOperationException("REPRO_SCENARIO is not set.");
		Directory.CreateDirectory(ResultsDirectory);

		var mauiMediaElement = (MauiMediaElement)page.Player.Handler!.PlatformView!;
		var playerElement = mauiMediaElement.Children.OfType<MediaPlayerElement>().Single();

		AppBarButton? fullWindowButton = null;
		AppBarButton? playPauseButton = null;
		var didFindButtons = await WaitUntilAsync(() =>
		{
			fullWindowButton ??= FindDescendant<AppBarButton>(playerElement.TransportControls, fullWindowButtonName);
			playPauseButton ??= FindDescendant<AppBarButton>(playerElement.TransportControls, playPauseButtonName);
			return fullWindowButton is not null && playPauseButton is not null;
		}, templateTimeout);

		if (!didFindButtons || fullWindowButton is null || playPauseButton is null)
		{
			throw new InvalidOperationException($"The transport controls template did not load: {fullWindowButtonName} found={fullWindowButton is not null}, {playPauseButtonName} found={playPauseButton is not null}.");
		}

		var workaroundStrings = scenario == "workaround" ? ApplyWorkaround(fullWindowButton, mauiMediaElement, playerElement) : null;

		var states = new List<object>();
		var presenterKindBeforeFirstClick = appWindow.Presenter.Kind;

		states.Add(await RecordStateAsync(1, "before the first click", true));

		Invoke(fullWindowButton);
		var reachedFullScreen = await WaitUntilAsync(() =>
			appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen
			&& IsShownFullScreen(mauiMediaElement, playerElement)
			&& DescribeIcon(fullWindowButton) == "SymbolIcon BackToWindow", stateChangeTimeout);
		states.Add(await RecordStateAsync(2, "after the first click (full screen)", reachedFullScreen));

		Invoke(fullWindowButton);
		var reachedWindowedAgain = await WaitUntilAsync(() =>
			appWindow.Presenter.Kind == presenterKindBeforeFirstClick
			&& !IsShownFullScreen(mauiMediaElement, playerElement)
			&& DescribeIcon(fullWindowButton) == "FontIcon E740", stateChangeTimeout);
		states.Add(await RecordStateAsync(3, "after the second click", reachedWindowedAgain));

		WriteResults(scenario, workaroundStrings, states);

		async Task<object> RecordStateAsync(int number, string label, bool reachedExpectedState)
		{
			var state = new
			{
				label,
				presenterKind = appWindow.Presenter.Kind.ToString(),
				isElementShownFullScreen = IsShownFullScreen(mauiMediaElement, playerElement),
				openPopupCount = VisualTreeHelper.GetOpenPopupsForXamlRoot(playerElement.XamlRoot).Count,
				reachedExpectedState,
				fullWindowButton = ReadButton(fullWindowButton),
				playPauseButton = ReadButton(playPauseButton)
			};

			await HandOverToPowerShellAsync(number, label);
			return state;
		}
	}

	static async Task HandOverToPowerShellAsync(int number, string label)
	{
		var readyContent = JsonSerializer.Serialize(new
		{
			processId = Environment.ProcessId,
			label,
			automationIds = new[] { fullWindowButtonName, playPauseButtonName }
		}, jsonOptions);
		File.WriteAllText(Path.Combine(ResultsDirectory, $"state-{number}.ready"), readyContent);

		var readPath = Path.Combine(ResultsDirectory, $"state-{number}.read");
		var didPowerShellRead = await WaitUntilAsync(() => File.Exists(readPath), handshakeTimeout, TimeSpan.FromMilliseconds(100));
		if (!didPowerShellRead)
		{
			throw new TimeoutException($"PowerShell did not signal state-{number}.read within {handshakeTimeout.TotalSeconds} seconds.");
		}
	}

	static object ApplyWorkaround(AppBarButton fullWindowButton, MauiMediaElement mauiMediaElement, MediaPlayerElement playerElement)
	{
		var enter = WinUIStrings.LoadEnterFullScreenText();
		var exit = WinUIStrings.LoadExitFullScreenText();

		Name(enter.Text);
		// Subscribed after the toolkit's own handler, so it runs after the element has moved into or out of full screen.
		fullWindowButton.Click += (_, _) => Name(IsShownFullScreen(mauiMediaElement, playerElement) ? exit.Text : enter.Text);

		var turkish = WinUIStrings.LoadInLanguage("tr-TR");
		var german = WinUIStrings.LoadInLanguage("de-DE");
		return new
		{
			enter = enter.Text,
			exit = exit.Text,
			isFromWinUI = enter.IsFromWinUI && exit.IsFromWinUI,
			trTR = new { enter = turkish.Enter, exit = turkish.Exit },
			deDE = new { enter = german.Enter, exit = german.Exit }
		};

		void Name(string text)
		{
			WinAutomationProperties.SetName(fullWindowButton, text);
			WinToolTipService.SetToolTip(fullWindowButton, text);
		}
	}

	static void WriteResults(string scenario, object? workaroundStrings, List<object> states)
	{
		var results = new
		{
			scenario,
			versions = new
			{
				mediaElement = InformationalVersionOf(typeof(MauiMediaElement)),
				mauiControls = InformationalVersionOf(typeof(Microsoft.Maui.Controls.Button)),
				windowsAppRuntime = Microsoft.Windows.ApplicationModel.WindowsAppRuntime.RuntimeInfo.AsString
			},
			uiCulture = CultureInfo.CurrentUICulture.Name,
			applicationLanguages = Windows.Globalization.ApplicationLanguages.Languages.ToArray(),
			workaroundStrings,
			states
		};
		File.WriteAllText(Path.Combine(ResultsDirectory, "results.json"), JsonSerializer.Serialize(results, jsonOptions));
		File.WriteAllText(Path.Combine(ResultsDirectory, "marker.txt"), $"REPRO_RESULT scenario={scenario} states={states.Count}");
	}

	static object ReadButton(AppBarButton button)
	{
		var peer = FrameworkElementAutomationPeer.CreatePeerForElement(button);
		return new
		{
			peerName = peer.GetName(),
			automationId = peer.GetAutomationId(),
			localizedControlType = peer.GetLocalizedControlType(),
			automationPropertiesName = WinAutomationProperties.GetName(button),
			toolTip = DescribeToolTip(WinToolTipService.GetToolTip(button)),
			visibility = button.Visibility.ToString(),
			icon = DescribeIcon(button)
		};
	}

	static string DescribeToolTip(object? toolTip) => toolTip switch
	{
		null => noToolTip,
		string text => text,
		Microsoft.UI.Xaml.Controls.ToolTip control => $"ToolTip: {control.Content}",
		_ => toolTip.GetType().Name
	};

	static string DescribeIcon(AppBarButton button) => button.Icon switch
	{
		FontIcon fontIcon => $"FontIcon {string.Join(' ', fontIcon.Glyph.Select(character => ((int)character).ToString("X4", CultureInfo.InvariantCulture)))}",
		SymbolIcon symbolIcon => $"SymbolIcon {symbolIcon.Symbol}",
		_ => "none"
	};

	static bool IsShownFullScreen(MauiMediaElement mauiMediaElement, MediaPlayerElement playerElement) => !mauiMediaElement.Children.Contains(playerElement);

	static void Invoke(AppBarButton button)
	{
		var invokeProvider = FrameworkElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke) as IInvokeProvider
			?? throw new InvalidOperationException($"{button.Name} has no Invoke pattern.");
		invokeProvider.Invoke();
	}

	static T? FindDescendant<T>(DependencyObject root, string name) where T : FrameworkElement
	{
		for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			var child = VisualTreeHelper.GetChild(root, index);
			if (child is T match && string.Equals(match.Name, name, StringComparison.Ordinal))
			{
				return match;
			}

			if (FindDescendant<T>(child, name) is T found)
			{
				return found;
			}
		}

		return null;
	}

	// Never blocks the UI thread: UI Automation calls from PowerShell are answered on it.
	static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan timeout, TimeSpan? pollInterval = null)
	{
		var deadline = DateTime.UtcNow + timeout;
		while (!condition())
		{
			if (DateTime.UtcNow >= deadline)
			{
				return false;
			}

			await Task.Delay(pollInterval ?? TimeSpan.FromMilliseconds(50));
		}

		return true;
	}

	static string InformationalVersionOf(Type type) => type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
}
