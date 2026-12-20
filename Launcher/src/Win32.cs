/*
 * AufBauWerk Erweiterungen für Vivendi
 * Copyright (C) 2024  Manuel Meitinger
 * 
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 * 
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 * 
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AufBauWerk.Vivendi.Launcher;

internal static partial class Win32
{
    #region Native

    private delegate bool EnumThreadWindowProc(nint window, nint lParam);
    private unsafe delegate int GetStringProc(nint window, char* buffer, int length);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumThreadWindows(int threadId, EnumThreadWindowProc fn, nint lParam);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parentWindow, nint afterChildWindow, string? className, string? windowText);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int GetClassNameW(nint window, char* className, int maxCount);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial int GetWindowLongW(nint window, int index);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint window, string text, string? caption, uint type);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SendMessageTimeoutW(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    #endregion

    public class NativeWindow
    {
        public static NativeWindow FromHandle(nint handle)
        {
            ArgumentOutOfRangeException.ThrowIfZero(handle);
            return new(handle);
        }

        private string? className = null;
        private readonly nint handle;
        private nint? style = null;
        private string? text = null;

        private NativeWindow(nint handle) => this.handle = handle;

        private T GetCached<T>(ref T? value, Func<nint, T> getter) => value ??= getter(handle);

        private bool HasStyle(int flags) => (GetCached(ref style, handle => GetWindowLongW(handle, -16 /* GWL_STYLE */)) & flags) == flags;

        public unsafe string ClassName => GetCached(ref className, handle => GetString(handle, GetClassNameW));

        public bool IsPassword => HasStyle(0x00000020 /* ES_PASSWORD */);

        public bool IsVisible => HasStyle(0x10000000 /* WS_VISIBLE */);

        public unsafe string Text
        {
            get => GetCached(ref text, handle => GetString(handle, (window, buffer, length) => (int)SendMessage(window, 0x000D /* WM_GETTEXT */, length, (nint)buffer)));
            set
            {
                fixed (char* chars = value)
                {
                    if (SendMessage(handle, 0x000C /* WM_SETTEXT */, 0, (nint)chars) is not 1)
                    {
                        throw new InvalidOperationException();
                    }
                }
                text = value;
            }
        }

        public void Click() => SendMessage(handle, 0x00F5 /* BM_CLICK */, 0, 0);

        public IEnumerable<NativeWindow> EnumerateChildren(string? className = null)
        {
            nint childHandle = 0;
            while ((childHandle = FindWindowExW(handle, childHandle, className, null)) is not 0)
            {
                yield return new(childHandle);
            }
        }
    }

    private unsafe static string GetString(nint handle, GetStringProc callback)
    {
        char[] buffer = new char[200];
    Retry:
        int length;
        fixed (char* ptr = buffer) { length = callback(handle, ptr, buffer.Length); }
        if (length is 0) { return string.Empty; }
        if (length == buffer.Length - 1)
        {
            buffer = new char[buffer.Length + 100];
            goto Retry;
        }
        return new string(buffer, 0, length);
    }

    private static nint SendMessage(nint window, uint message, nint wParam, nint lParam) => SendMessageTimeoutW(window, message, wParam, lParam, flags: 0x0020 /* SMTO_ERRORONEXIT */, timeout: 5000, out nint result) is not 0 ? result : throw new Win32Exception(Marshal.GetLastPInvokeError() switch { 0 => 31 /* ERROR_GEN_FAILURE */, int error => error });

    public static IEnumerable<NativeWindow> EnumerateWindows(this ProcessThread thread)
    {
        List<nint> handles = [];
        EnumThreadWindows(thread.Id, (handle, _) => { handles.Add(handle); return true; }, 0);
        foreach (nint handle in handles)
        {
            yield return NativeWindow.FromHandle(handle);
        }
    }

    public static bool IsControlKeyPressed() => (GetAsyncKeyState(0x11 /* VK_CONTROL */) & 0x8000) is not 0;

    public static void SetForeground(this Process process) => SetForegroundWindow(process.MainWindowHandle);

    public static void ShowError(string message) => MessageBoxW(0, message, "Vivendi Launcher", 0x00010010 /* MB_OK | MB_ICONERROR | MB_SETFOREGROUND */);
}
