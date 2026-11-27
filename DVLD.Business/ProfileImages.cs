using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace DVLD.Business
{
    public static class ProfileImages
    {
        public const int MaximumBytes = 5 * 1024 * 1024;
        private const int MaximumDimension = 4096;

        // The returned bitmap owns its pixel data and does not depend on the input stream.
        public static Bitmap Open(byte[] bytes)
        {
            if (bytes == null) return null;
            WorkspaceService.Require(bytes.Length is > 0 and <= MaximumBytes, "Choose an image no larger than 5 MiB.");
            try
            {
                using var stream = new MemoryStream(bytes, writable: false);
                using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
                var format = image.RawFormat;
                WorkspaceService.Require(format.Equals(ImageFormat.Png) || format.Equals(ImageFormat.Jpeg) ||
                    format.Equals(ImageFormat.Bmp) || format.Equals(ImageFormat.Gif), "Choose a PNG, JPEG, BMP, or GIF photo.");
                WorkspaceService.Require(image.Width <= MaximumDimension && image.Height <= MaximumDimension,
                    "Choose a photo no larger than 4096 × 4096 pixels.");
                return new Bitmap(image);
            }
            catch (Exception error) when (error is ArgumentException or ExternalException or OutOfMemoryException)
            {
                throw new BusinessException("Choose a readable image file.");
            }
        }
    }
}
