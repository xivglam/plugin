using System;
using System.Runtime.InteropServices;

namespace Xivglam;

internal static partial class Clipboard
{
    private const uint UnicodeText = 13;
    private const nuint LongestText = 8192;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan LookAgain = TimeSpan.FromMilliseconds(500);

    private static uint seen;
    private static int tries;
    private static DateTime next;
    private static DateTime look;
    private static string text = string.Empty;

    public static string Text
    {
        get
        {
            if (DateTime.UtcNow >= look)
            {
                look = DateTime.UtcNow + LookAgain;
                LetWineNoticeNewText();
            }

            var change = GetClipboardSequenceNumber();
            if (change != seen)
            {
                seen = change;
                text = string.Empty;
                tries = 20;
                next = default;
            }

            if (tries > 0 && DateTime.UtcNow >= next)
            {
                tries--;
                next = DateTime.UtcNow + Pause;
                if (TryRead(out var read))
                {
                    text = read;
                    tries = 0;
                }
            }

            return text;
        }
    }

    private static void LetWineNoticeNewText() => IsClipboardFormatAvailable(UnicodeText);

    private static bool TryRead(out string read)
    {
        read = string.Empty;
        if (!IsClipboardFormatAvailable(UnicodeText)) return true;
        if (!OpenClipboard(0)) return false;
        try
        {
            var memory = GetClipboardData(UnicodeText);
            if (memory == 0 || GlobalSize(memory) / sizeof(char) > LongestText) return true;
            var characters = GlobalLock(memory);
            if (characters == 0) return true;
            read = Marshal.PtrToStringUni(characters) ?? string.Empty;
            GlobalUnlock(memory);
            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetClipboardSequenceNumber();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);
}
