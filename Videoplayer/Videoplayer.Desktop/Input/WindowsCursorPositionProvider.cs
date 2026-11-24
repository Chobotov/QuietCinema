using System.Runtime.InteropServices;
using Videoplayer.Services;

namespace Videoplayer.Desktop.Input;

public sealed class WindowsCursorPositionProvider : ICursorPositionProvider
{
    public bool TryGetPosition(out CursorPosition position)
    {
        if (GetCursorPos(out var point))
        {
            position = new CursorPosition(point.X, point.Y);
            return true;
        }

        position = default;
        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out Point point);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }
}
