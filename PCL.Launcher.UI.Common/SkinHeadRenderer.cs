using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace PCL.UI;

public static class SkinHeadRenderer
{
    public static RenderTargetBitmap CreateHeadBitmap(Bitmap skin, int headSize)
    {
        var scale = Math.Max(1, skin.PixelSize.Width / 64);
        var faceRect = new Rect(8 * scale, 8 * scale, 8 * scale, 8 * scale);
        var hasHat = skin.PixelSize.Width >= 64 && skin.PixelSize.Height >= 32;
        var hatRect = new Rect(40 * scale, 8 * scale, 8 * scale, 8 * scale);
        var target = new RenderTargetBitmap(new PixelSize(headSize, headSize));
        using var context = target.CreateDrawingContext();
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
        {
            var inner = headSize - headSize / 8;
            var offset = headSize / 16;
            context.DrawImage(skin, faceRect, new Rect(offset, offset, inner, inner));
            if (hasHat) context.DrawImage(skin, hatRect, new Rect(0, 0, headSize, headSize));
        }
        return target;
    }
}
