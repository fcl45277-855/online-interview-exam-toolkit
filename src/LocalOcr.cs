using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal static class LocalOcr
{
    internal static async Task<string> ReadAsync(byte[] png, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        var lang = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(
            l => l.LanguageTag.StartsWith(Ui.Pick("zh-Hans","en-"), StringComparison.OrdinalIgnoreCase));
        var engine = lang == null ? OcrEngine.TryCreateFromUserProfileLanguages() : OcrEngine.TryCreateFromLanguage(lang);
        if (engine == null) throw new InvalidOperationException(Ui.Pick("未找到本机 OCR 语言包，请先在 Windows 中安装文字识别语言包。", "Install a Windows OCR language pack first."));
        using (var stream = new InMemoryRandomAccessStream())
        {
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(png);
                await writer.StoreAsync().AsTask(stop);
                writer.DetachStream();
            }
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(stop);
            double scale = Math.Min(1.0, (double)OcrEngine.MaxImageDimension / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
            var transform = new BitmapTransform {
                ScaledWidth = (uint)Math.Max(1, decoder.PixelWidth * scale),
                ScaledHeight = (uint)Math.Max(1, decoder.PixelHeight * scale)
            };
            using (var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(stop))
            {
                var result = await engine.RecognizeAsync(bitmap).AsTask(stop);
                var output = new StringBuilder();
                foreach(var line in result.Lines)
                {
                    var value = Regex.Replace(line.Text.Trim(), @"(?<=[\u3400-\u9fff\u3000-\u303f\uff01-\uff60]) +(?=[\u3400-\u9fff\u3000-\u303f\uff01-\uff60])", "");
                    if (value.Length > 0) output.AppendLine(value);
                }
                string text = output.ToString().Trim();
                if (text.Length == 0) throw new InvalidOperationException(Ui.Pick("未识别到文字。请放大文字后重试，未上传原图。", "No text found. Enlarge the text and try again. No image was sent."));
                return text;
            }
        }
    }
}
