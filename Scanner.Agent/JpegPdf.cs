using System.Globalization;
using System.Text;

namespace Scanner;

public static class JpegPdf
{
    public static byte[] Build(IReadOnlyList<byte[]> pages)
    {
        if (pages.Count == 0) throw new ArgumentException("Sem páginas.");
        var info = pages.Select(ReadJpeg).ToArray();
        using var ms = new MemoryStream();
        void Text(string value) => ms.Write(Encoding.ASCII.GetBytes(value));

        Text("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        var count = pages.Count;
        var pageObj = new int[count];
        var contentObj = new int[count];
        var imageObj = new int[count];
        var next = 3;
        for (var i = 0; i < count; i++)
        {
            pageObj[i] = next++;
            contentObj[i] = next++;
            imageObj[i] = next++;
        }

        void Obj(int id, Action write)
        {
            offsets.Add(ms.Position);
            Text($"{id} 0 obj\n");
            write();
            Text("endobj\n");
        }

        Obj(1, () => Text("<< /Type /Catalog /Pages 2 0 R >>\n"));
        Obj(2, () =>
        {
            var kids = string.Join(" ", pageObj.Select(id => $"{id} 0 R"));
            Text($"<< /Type /Pages /Count {count} /Kids [{kids}] >>\n");
        });

        for (var i = 0; i < count; i++)
        {
            var page = info[i];
            var w = (page.Width * 72.0 / page.Dpi).ToString("0.##", CultureInfo.InvariantCulture);
            var h = (page.Height * 72.0 / page.Dpi).ToString("0.##", CultureInfo.InvariantCulture);
            var content = Encoding.ASCII.GetBytes($"q\n{w} 0 0 {h} 0 0 cm\n/Im0 Do\nQ\n");
            var space = page.Components == 1 ? "/DeviceGray" : page.Components == 4 ? "/DeviceCMYK" : "/DeviceRGB";
            var jpeg = pages[i];

            Obj(pageObj[i], () => Text(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] " +
                $"/Contents {contentObj[i]} 0 R /Resources << /XObject << /Im0 {imageObj[i]} 0 R >> >> >>\n"));
            Obj(contentObj[i], () =>
            {
                Text($"<< /Length {content.Length} >>\nstream\n");
                ms.Write(content);
                Text("\nendstream\n");
            });
            Obj(imageObj[i], () =>
            {
                Text($"<< /Type /XObject /Subtype /Image /Width {page.Width} /Height {page.Height} " +
                     $"/ColorSpace {space} /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
                ms.Write(jpeg);
                Text("\nendstream\n");
            });
        }

        var xref = ms.Position;
        Text($"xref\n0 {next}\n");
        Text("0000000000 65535 f \n");
        for (var i = 1; i < next; i++)
            Text($"{offsets[i]:D10} 00000 n \n");
        Text($"trailer\n<< /Size {next} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    private static Jpeg ReadJpeg(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
            throw new InvalidDataException("A página não é um JPEG.");

        int? width = null, height = null, components = null, dpi = null;
        var i = 2;
        while (i + 3 < data.Length && data[i] == 0xFF)
        {
            while (i < data.Length && data[i] == 0xFF) i++;
            if (i >= data.Length) break;
            var marker = data[i++];
            if (marker is 0xD9 or 0xDA) break;
            if (marker is 0x01 or >= 0xD0 and <= 0xD7) continue;
            if (i + 1 >= data.Length) break;
            var len = (data[i] << 8) | data[i + 1];
            if (len < 2 || i + len > data.Length) break;

            if (marker == 0xE0 && len >= 16 &&
                data[i + 2] == (byte)'J' && data[i + 3] == (byte)'F' &&
                data[i + 4] == (byte)'I' && data[i + 5] == (byte)'F')
            {
                var unit = data[i + 9];
                var density = (data[i + 10] << 8) | data[i + 11];
                if (unit == 1 && density > 0) dpi = density;
                if (unit == 2 && density > 0) dpi = (int)Math.Round(density * 2.54);
            }

            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 && len >= 8)
            {
                height = (data[i + 3] << 8) | data[i + 4];
                width = (data[i + 5] << 8) | data[i + 6];
                components = data[i + 7];
            }

            i += len;
        }

        if (width is null || height is null || components is null || width == 0 || height == 0)
            throw new InvalidDataException("JPEG sem tamanho de página.");
        return new Jpeg(width.Value, height.Value, components.Value, dpi is > 0 ? dpi.Value : 200);
    }

    private readonly record struct Jpeg(int Width, int Height, int Components, int Dpi);
}
