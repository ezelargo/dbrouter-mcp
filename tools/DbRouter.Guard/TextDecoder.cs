using System.Text;

namespace DbRouter.Guard;

internal static class TextDecoder
{
    private const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>Null if it is not text that can be checked.</summary>
    public static string? Decode(byte[] content)
    {
        if (content.Length > MaxBytes)
        {
            return null;
        }

        var text = content switch
        {
            [0xFF, 0xFE, 0, 0, ..] => null,
            [0xFF, 0xFE, ..] => Try(Encoding.Unicode, content[2..]),
            [0xFE, 0xFF, ..] => Try(Encoding.BigEndianUnicode, content[2..]),
            _ when !content.Contains((byte)0) => Try(Encoding.UTF8, content) ?? Encoding.Latin1.GetString(content),

            // UTF-16 without its mark: one of each two bytes is zero in most languages of Europe.
            _ => Zeros(content, 1) > content.Length / 4 ? Try(Encoding.Unicode, content)
                : Zeros(content, 0) > content.Length / 4 ? Try(Encoding.BigEndianUnicode, content)
                : null,
        };
        return text is null || text.Any(c => c < ' ' && c is not ('\t' or '\n' or '\r' or '\f')) ? null : text.TrimStart('\uFEFF');
    }

    private static int Zeros(byte[] content, int start)
    {
        var zeros = 0;
        for (var i = start; i < content.Length; i += 2)
        {
            zeros += content[i] == 0 ? 1 : 0;
        }

        return zeros;
    }

    private static string? Try(Encoding encoding, byte[] content)
    {
        try
        {
            return Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
                .GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
