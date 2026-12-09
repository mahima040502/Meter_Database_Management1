using System.Text;

namespace MDMS.Infrastructure.Phase2Operations;

public static class PdfDocumentBuilder
{
    private const int LinesPerPage = 42;

    public static byte[] Create(string title, IEnumerable<string> lines)
    {
        static string Escape(string s) =>
            s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)").Replace("\r", " ").Replace("\n", " ");

        var allLines = new List<string>
        {
            title,
            $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC",
            string.Empty
        };
        allLines.AddRange(lines.Select(l => l.Length > 105 ? l[..102] + "..." : l));

        var chunks = new List<List<string>>();
        for (int i = 0; i < allLines.Count; i += LinesPerPage)
            chunks.Add(allLines.Skip(i).Take(LinesPerPage).ToList());
        if (chunks.Count == 0)
            chunks.Add([title]);

        // Objects:
        // 1: Catalog, 2: Pages, 3: Font (Helvetica)
        // Then per page i: Page object (4 + 2*i), Content stream object (5 + 2*i)
        var objects = new List<string>();
        var pageRefs = new List<string>();
        for (int i = 0; i < chunks.Count; i++)
            pageRefs.Add($"{4 + i * 2} 0 R");

        objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
        objects.Add($"<< /Type /Pages /Kids [{string.Join(" ", pageRefs)}] /Count {chunks.Count} >>");
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (int i = 0; i < chunks.Count; i++)
        {
            int pageObjNum = 4 + i * 2;
            int contentObjNum = pageObjNum + 1;
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentObjNum} 0 R >>");

            var chunk = chunks[i];
            var streamBuilder = new StringBuilder();
            streamBuilder.Append("BT ");
            if (i == 0)
            {
                streamBuilder.Append("/F1 15 Tf 45 795 Td (").Append(Escape(chunk[0])).Append(") Tj /F1 9.5 Tf");
                foreach (var line in chunk.Skip(1))
                    streamBuilder.Append(" 0 -16 Td (").Append(Escape(line)).Append(") Tj");
            }
            else
            {
                streamBuilder.Append("/F1 9.5 Tf 45 795 Td (").Append(Escape($"{title} (Page {i + 1} of {chunks.Count})")).Append(") Tj");
                foreach (var line in chunk)
                    streamBuilder.Append(" 0 -16 Td (").Append(Escape(line)).Append(") Tj");
            }
            streamBuilder.Append($" 0 -18 Td (Page {i + 1} of {chunks.Count}) Tj ET");
            var stream = streamBuilder.ToString();
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}\nendstream");
        }

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
