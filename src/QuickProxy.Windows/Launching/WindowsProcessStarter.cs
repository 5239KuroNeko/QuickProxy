using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using QuickProxy.Core.Contracts;

namespace QuickProxy.Windows.Launching;

internal sealed partial class WindowsProcessStarter : IProcessStarter
{
    private const uint CreateNewConsole = 0x00000010;
    private const uint CreateUnicodeEnvironment = 0x00000400;

    public void Start(LaunchSpec spec, ProcessLaunchMode mode)
    {
        if (mode == ProcessLaunchMode.InteractiveConsole)
        {
            StartInteractiveConsole(spec);
            return;
        }

        StartApplication(spec);
    }

    private static void StartApplication(LaunchSpec spec)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = spec.FileName,
            Arguments = spec.Arguments,
            WorkingDirectory = spec.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = false,
        };

        ApplyEnvironment(startInfo, spec.EnvironmentOverrides);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start '{spec.FileName}'.");
    }

    private static void ApplyEnvironment(
        ProcessStartInfo startInfo,
        IReadOnlyDictionary<string, string> overrides)
    {
        var inherited = startInfo.Environment.Select(
            pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)).ToList();
        var merged = ProcessEnvironment.Merge(inherited, overrides);

        startInfo.Environment.Clear();
        foreach (var pair in merged)
        {
            startInfo.Environment[pair.Key] = pair.Value;
        }
    }

    private static void StartInteractiveConsole(LaunchSpec spec)
    {
        var inherited = new List<KeyValuePair<string, string?>>();
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            inherited.Add(new KeyValuePair<string, string?>(
                entry.Key.ToString()!,
                entry.Value?.ToString()));
        }

        var environmentBlock = ProcessEnvironment.ToBlock(
            ProcessEnvironment.Merge(inherited, spec.EnvironmentOverrides));
        var commandLine = QuoteCommandLineArgument(spec.FileName) + " " + spec.Arguments;
        var startupInfo = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
        var environmentPointer = Marshal.StringToHGlobalUni(environmentBlock);
        var commandLinePointer = IntPtr.Zero;
        try
        {
            // lpCommandLine is a writable LPWSTR; CreateProcessW may transiently
            // modify it, so pass an owned native copy, never the managed string.
            commandLinePointer = Marshal.StringToHGlobalUni(commandLine);
            if (!CreateProcess(
                spec.FileName,
                commandLinePointer,
                IntPtr.Zero,
                IntPtr.Zero,
                inheritHandles: false,
                CreateNewConsole | CreateUnicodeEnvironment,
                environmentPointer,
                spec.WorkingDirectory,
                ref startupInfo,
                out var processInformation))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    $"Failed to start '{spec.FileName}'.");
            }

            _ = CloseHandle(processInformation.Thread);
            _ = CloseHandle(processInformation.Process);
        }
        finally
        {
            if (commandLinePointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(commandLinePointer);
            }

            Marshal.FreeHGlobal(environmentPointer);
        }
    }

    private static string QuoteCommandLineArgument(string value)
    {
        if (value.Length > 0 && value.IndexOfAny([' ', '\t', '"']) < 0)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 2).Append('"');
        var backslashes = 0;
        foreach (var character in value)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                builder.Append('\\', (backslashes * 2) + 1).Append('"');
                backslashes = 0;
                continue;
            }

            builder.Append('\\', backslashes).Append(character);
            backslashes = 0;
        }

        builder.Append('\\', backslashes * 2).Append('"');
        return builder.ToString();
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport(
        "kernel32.dll",
        EntryPoint = "CreateProcessW",
        SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcess(
        string? applicationName,
        IntPtr commandLine,
        IntPtr processAttributes,
        IntPtr threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint creationFlags,
        IntPtr environment,
        string? currentDirectory,
        ref StartupInfo startupInfo,
        out ProcessInformation processInformation);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public IntPtr Reserved2;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public uint ProcessId;
        public uint ThreadId;
    }
}
