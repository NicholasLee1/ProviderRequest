using System.Globalization;
using System.Text;

internal sealed class CsvSubmissionStore(string directory, TimeZoneInfo timeZone, TimeProvider clock)
{
    private static readonly UTF8Encoding CsvEncoding = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly char[] FormulaPrefixes = ['=', '+', '-', '@', '＝', '＋', '－', '＠'];

    public async Task SaveAsync(
        IReadOnlyList<string> columns,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancellationToken)
    {
        var localDate = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone);
        var date = localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var destination = Path.Combine(directory, $"Provider_{values["npi"]}_Request_{date}.csv");
        var temporary = Path.Combine(directory, $".provider-request-{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await using (var writer = new StreamWriter(stream, CsvEncoding, leaveOpen: true))
                {
                    writer.NewLine = "\r\n";
                    await writer.WriteLineAsync(
                        string.Join(",", columns.Select(Quote)).AsMemory(), cancellationToken);
                    await writer.WriteLineAsync(
                        string.Join(",", columns.Select(column => Quote(values[column]))).AsMemory(),
                        cancellationToken);
                }

                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            // Publish only the complete CSV. The staging file is on the same share and volume.
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Cleanup must not replace the original write error.
            }
        }
    }

    private static string Quote(string value)
    {
        var start = value.TrimStart();
        if (start.Length > 0 && FormulaPrefixes.Contains(start[0]))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
