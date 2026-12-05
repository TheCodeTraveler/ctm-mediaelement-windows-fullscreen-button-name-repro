using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FullScreenButtonNameRepro;

// The same logic the proposed library fix would use to get WinUI's own, translated texts for the full-screen button.
static partial class WinUIStrings
{
	const string winUIModuleName = "Microsoft.ui.xaml.dll";
	const uint enterFullScreenStringId = 5275;
	const uint exitFullScreenStringId = 5276;
	const uint muiLanguageName = 0x8;

	public static (string Text, bool IsFromWinUI) LoadEnterFullScreenText() => LoadOrDefault(enterFullScreenStringId, "Full Screen");

	public static (string Text, bool IsFromWinUI) LoadExitFullScreenText() => LoadOrDefault(exitFullScreenStringId, "Exit Full Screen");

	// A new thread, because the preferred UI language is per thread and the app's other threads keep theirs.
	public static (string Enter, string Exit) LoadInLanguage(string languageName)
	{
		(string Enter, string Exit) texts = default;
		Exception? failure = null;

		var thread = new Thread(() =>
		{
			try
			{
				if (!SetThreadPreferredUILanguages(muiLanguageName, languageName + "\0", out _))
				{
					throw new Win32Exception(Marshal.GetLastWin32Error());
				}

				texts = (LoadEnterFullScreenText().Text, LoadExitFullScreenText().Text);
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		});
		thread.Start();
		thread.Join();

		return failure is null ? texts : throw new InvalidOperationException($"Loading the texts for {languageName} failed.", failure);
	}

	static (string Text, bool IsFromWinUI) LoadOrDefault(uint stringId, string englishText)
	{
		var module = GetModuleHandle(winUIModuleName);
		if (module == IntPtr.Zero)
		{
			return (englishText, false);
		}

		// A buffer size of 0 returns a read-only pointer into the string table of the module's MUI file for the preferred UI language.
		var length = LoadString(module, stringId, out var text, 0);
		return length > 0 ? (Marshal.PtrToStringUni(text, length) ?? englishText, true) : (englishText, false);
	}

	[LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
	private static partial IntPtr GetModuleHandle(string moduleName);

	[LibraryImport("user32.dll", EntryPoint = "LoadStringW")]
	private static partial int LoadString(IntPtr module, uint stringId, out IntPtr text, int bufferSize);

	[LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetThreadPreferredUILanguages(uint flags, string languages, out uint languageCount);
}
