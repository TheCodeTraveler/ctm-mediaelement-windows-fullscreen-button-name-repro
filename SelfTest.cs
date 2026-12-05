using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using WinAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WinToolTipService = Microsoft.UI.Xaml.Controls.ToolTipService;

namespace FullScreenButtonNameRepro;

static class SelfTest
{
	const string fullWindowButtonName = "FullWindowButton";
	const string playPauseButtonName = "PlayPauseButton";
	const string volumeMuteButtonName = "VolumeMuteButton";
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
		try
		{
			var appWindow = ((Microsoft.UI.Xaml.Window)page.Window.Handler!.PlatformView!).AppWindow;
			await RunAsync(page, appWindow);
			Environment.Exit(0);
		}
		catch (Exception exception)
		{
			Directory.CreateDirectory(ResultsDirectory);
			File.WriteAllText(Path.Combine(ResultsDirectory, "error.txt"), $"REPRO_ERROR scenario={Scenario} {exception}");
			Environment.Exit(1);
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
		AppBarButton? volumeMuteButton = null;
		var didFindButtons = await WaitUntilAsync(() =>
		{
			fullWindowButton ??= FindDescendant<AppBarButton>(playerElement.TransportControls, fullWindowButtonName);
			playPauseButton ??= FindDescendant<AppBarButton>(playerElement.TransportControls, playPauseButtonName);
			volumeMuteButton ??= FindDescendant<AppBarButton>(playerElement.TransportControls, volumeMuteButtonName);
			return fullWindowButton is not null && playPauseButton is not null && volumeMuteButton is not null
				&& IsLaidOut(fullWindowButton) && IsLaidOut(playPauseButton) && IsLaidOut(volumeMuteButton);
		}, templateTimeout);

		if (!didFindButtons || fullWindowButton is null || playPauseButton is null || volumeMuteButton is null)
		{
			throw new InvalidOperationException($"The transport controls template did not load or lay out: {fullWindowButtonName} found={fullWindowButton is not null}, {playPauseButtonName} found={playPauseButton is not null}, {volumeMuteButtonName} found={volumeMuteButton is not null}.");
		}

		var workaroundStrings = scenario == "workaround" ? ApplyWorkaround(fullWindowButton, mauiMediaElement, playerElement) : null;
		if (workaroundStrings is not null)
		{
			WriteJson("workaround-strings.json", workaroundStrings);
		}

		var states = new List<object>();
		var presenterKindBeforeFirstClick = appWindow.Presenter.Kind;

		states.Add(await RecordStateAsync(1, "before the first click", true));

		Invoke(fullWindowButton);
		var didReachFullScreen = await WaitUntilAsync(() =>
			appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen
			&& IsShownFullScreen(mauiMediaElement, playerElement)
			&& DescribeIcon(fullWindowButton) == "SymbolIcon BackToWindow"
			&& IsLaidOut(fullWindowButton) && IsLaidOut(playPauseButton) && IsLaidOut(volumeMuteButton), stateChangeTimeout);
		states.Add(await RecordStateAsync(2, "after the first click (full screen)", didReachFullScreen));

		Invoke(fullWindowButton);
		var didReturnToWindow = await WaitUntilAsync(() =>
			appWindow.Presenter.Kind == presenterKindBeforeFirstClick
			&& !IsShownFullScreen(mauiMediaElement, playerElement)
			&& DescribeIcon(fullWindowButton) == "FontIcon E740"
			&& IsLaidOut(fullWindowButton) && IsLaidOut(playPauseButton) && IsLaidOut(volumeMuteButton), stateChangeTimeout);
		states.Add(await RecordStateAsync(3, "after the second click", didReturnToWindow));

		WriteResults(scenario, workaroundStrings, states);

		async Task<object> RecordStateAsync(int number, string label, bool reachedExpectedState)
		{
			var state = new
			{
				label,
				presenterKind = Diagnose(() => appWindow.Presenter.Kind.ToString()),
				isElementShownFullScreen = IsShownFullScreen(mauiMediaElement, playerElement),
				openPopupCount = Diagnose(() => VisualTreeHelper.GetOpenPopupsForXamlRoot(playerElement.XamlRoot).Count),
				reachedExpectedState,
				fullWindowButton = ReadButton(fullWindowButton),
				playPauseButton = ReadButton(playPauseButton),
				volumeMuteButton = ReadButton(volumeMuteButton),
				visibleButtons = Diagnose(() => ReadVisibleButtons(playerElement))
			};

			// Written before the hand-over so a later crash or timeout cannot lose this state.
			WriteJson($"state-{number}.json", state);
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
			automationIds = new[] { fullWindowButtonName, playPauseButtonName, volumeMuteButtonName }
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

		SetNameAndToolTip(enter.Text);
		// Subscribed after the toolkit's own handler, so it runs after the element has moved into or out of full screen.
		fullWindowButton.Click += (_, _) => SetNameAndToolTip(IsShownFullScreen(mauiMediaElement, playerElement) ? exit.Text : enter.Text);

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

		void SetNameAndToolTip(string text)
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
			uiCulture = CultureInfo.CurrentUICulture.Name,
			applicationLanguages = Diagnose(() => Windows.Globalization.ApplicationLanguages.Languages.ToArray()),
			versions = new
			{
				mediaElement = Diagnose(() => InformationalVersionOf(typeof(MauiMediaElement))),
				mauiControls = Diagnose(() => InformationalVersionOf(typeof(Microsoft.Maui.Controls.Button)))
			},
			modules = new
			{
				winUI = Diagnose(() => DescribeModule("Microsoft.ui.xaml.dll")),
				windowsAppRuntime = Diagnose(() => DescribeModule("Microsoft.WindowsAppRuntime.dll"))
			},
			winUITranslationFiles = Diagnose(DescribeTranslationFiles),
			workaroundStrings,
			states
		};
		WriteJson("results.json", results);
		File.WriteAllText(Path.Combine(ResultsDirectory, "marker.txt"), $"REPRO_RESULT scenario={scenario} states={states.Count}");
	}

	static void WriteJson(string fileName, object value) => File.WriteAllText(Path.Combine(ResultsDirectory, fileName), JsonSerializer.Serialize(value, jsonOptions));

	// A failing diagnostic must never stop the evidence from being written.
	static object Diagnose<T>(Func<T> read)
	{
		try
		{
			return read()!;
		}
		catch (Exception exception)
		{
			return $"unavailable: {exception.GetType().Name}: {exception.Message}";
		}
	}

	static object DescribeModule(string moduleName)
	{
		var module = FindLoadedModule(moduleName);
		var moduleDirectory = Path.GetDirectoryName(module.FileName) ?? string.Empty;
		return new
		{
			fileVersion = module.FileVersionInfo.FileVersion,
			isLoadedFromAppFolder = string.Equals(moduleDirectory.TrimEnd(Path.DirectorySeparatorChar), AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
		};
	}

	static object DescribeTranslationFiles()
	{
		var moduleDirectory = Path.GetDirectoryName(FindLoadedModule("Microsoft.ui.xaml.dll").FileName) ?? string.Empty;
		return new
		{
			enUS = File.Exists(Path.Combine(moduleDirectory, "en-US", "Microsoft.ui.xaml.dll.mui")),
			trTR = File.Exists(Path.Combine(moduleDirectory, "tr-TR", "Microsoft.ui.xaml.dll.mui")),
			deDE = File.Exists(Path.Combine(moduleDirectory, "de-DE", "Microsoft.ui.xaml.dll.mui"))
		};
	}

	static ProcessModule FindLoadedModule(string moduleName) =>
		Process.GetCurrentProcess().Modules.Cast<ProcessModule>().FirstOrDefault(module => string.Equals(module.ModuleName, moduleName, StringComparison.OrdinalIgnoreCase))
		?? throw new FileNotFoundException($"{moduleName} is not loaded in this process.");

	static List<object> ReadVisibleButtons(MediaPlayerElement playerElement)
	{
		var buttons = new List<object>();
		CollectVisibleButtons(playerElement.TransportControls, buttons);
		return buttons;
	}

	static void CollectVisibleButtons(DependencyObject root, List<object> buttons)
	{
		for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			var child = VisualTreeHelper.GetChild(root, index);
			if (child is ButtonBase button && button.Visibility is Microsoft.UI.Xaml.Visibility.Visible && button.ActualWidth > 0)
			{
				buttons.Add(new
				{
					name = button.Name,
					isEnabled = button.IsEnabled,
					peerName = Diagnose(() => FrameworkElementAutomationPeer.CreatePeerForElement(button).GetName()),
					toolTip = DescribeToolTip(WinToolTipService.GetToolTip(button))
				});
			}

			CollectVisibleButtons(child, buttons);
		}
	}

	static object ReadButton(AppBarButton button)
	{
		var peer = FrameworkElementAutomationPeer.CreatePeerForElement(button);
		return new
		{
			peerName = Diagnose(() => peer.GetName()),
			automationId = Diagnose(() => peer.GetAutomationId()),
			localizedControlType = Diagnose(() => peer.GetLocalizedControlType()),
			automationPropertiesName = Diagnose(() => WinAutomationProperties.GetName(button)),
			toolTip = Diagnose(() => DescribeToolTip(WinToolTipService.GetToolTip(button))),
			visibility = button.Visibility.ToString(),
			isEnabled = button.IsEnabled,
			actualWidth = button.ActualWidth,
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

	// Invoke raises Click synchronously, so a state recorded right after it would otherwise be read before any layout pass.
	static bool IsLaidOut(FrameworkElement element) => element.XamlRoot is not null && element.ActualWidth > 0;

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
