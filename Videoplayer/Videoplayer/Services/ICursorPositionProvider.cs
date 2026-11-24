using System;

namespace Videoplayer.Services;

public readonly record struct CursorPosition(int X, int Y);

public interface ICursorPositionProvider
{
    bool TryGetPosition(out CursorPosition position);
}

public static class CursorPositionProviderFactory
{
    public static Func<ICursorPositionProvider?>? Create { get; set; }
}
