using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;

namespace Lumen.iOS;

// On return from a different app a cached glyph atlas can contain partially
// missing letters. Drop stale GPU resources once, on the render thread with
// the correct Skia context current, before rendering the journal or PIN.
sealed class ResumeSurface : Control
{
    bool pending;

    public void Refresh(SecureRoot root)
    {
        if (Parent == null)
        {
            IsHitTestVisible = false;
            ZIndex = -1;
            root.Children.Insert(0, this);
        }
        pending = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (!pending || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        pending = false;
        context.Custom(new RefreshOperation(new Rect(Bounds.Size)));
    }

    sealed class RefreshOperation(Rect bounds) : ICustomDrawOperation
    {
        int completed;
        public Rect Bounds { get; } = bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (Interlocked.Exchange(ref completed, 1) != 0) return;
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            lease?.GrContext?.PurgeResources();
        }
    }
}
