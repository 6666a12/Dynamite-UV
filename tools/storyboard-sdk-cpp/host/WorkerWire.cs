using System.Buffers;
using System.Text;

namespace DynamiteUniverse.Storyboard.Sdk.CppHost;

internal sealed class WorkerWire(Stream input, Stream output, CancellationToken cancellation)
{
    private const int MaxDecodedResponse = 4 * 1024 * 1024;
    private const int MaxRequest = 4 * 1024 * 1024 + 128;
    private const int MaxSceneFrame = 2 * (64 * 1024) + 7; // "chunk ", hex, optional CR
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly byte[] _buffer = new byte[8192];
    private int _offset, _count;

    internal (string Opcode, string[] Args)? Read() => Read(MaxRequest);

    internal string ReadScene()
    {
        var source = new StringBuilder();
        while (true)
        {
            switch (Read(MaxSceneFrame))
            {
                case ("chunk", [var text]) when text.Length != 0: source.Append(text); break;
                case ("end", []): return source.ToString();
                case ("fail", [var message]): throw new InvalidDataException($"C++ generator failed: {Abbreviate(message)}");
                case null: throw new InvalidDataException("C++ worker exited before submitting a complete scene.");
                default: throw new InvalidDataException("Expected a nonempty scene chunk or the scene terminator.");
            }
        }
    }

    internal static string Abbreviate(string message) => message.Length <= 1000 ? message : message[..999] + "…";

    private (string Opcode, string[] Args)? Read(int maxLine)
    {
        cancellation.ThrowIfCancellationRequested();
        var line = new ArrayBufferWriter<byte>();
        while (true)
        {
            if (_offset == _count)
            {
                cancellation.ThrowIfCancellationRequested();
                _count = input.ReadAsync(_buffer.AsMemory(), cancellation).AsTask().WaitAsync(cancellation).GetAwaiter().GetResult();
                _offset = 0;
                if (_count == 0)
                {
                    if (line.WrittenCount == 0) return null;
                    throw new InvalidDataException("Truncated worker protocol line.");
                }
            }
            var remaining = _buffer.AsSpan(_offset, _count - _offset);
            var end = remaining.IndexOf((byte)'\n');
            var amount = end < 0 ? remaining.Length : end;
            if (line.WrittenCount + amount > maxLine) throw new InvalidDataException("Worker protocol line exceeds its size limit.");
            line.Write(remaining[..amount]);
            _offset += amount + (end >= 0 ? 1 : 0);
            if (end >= 0) return Parse(line.WrittenSpan);
        }
    }

    private static (string, string[]) Parse(ReadOnlySpan<byte> raw)
    {
        if (raw.EndsWith("\r"u8)) raw = raw[..^1];
        foreach (var value in raw)
            if (value is not (>= 32 and <= 126)) throw new InvalidDataException("Worker protocol framing must be ASCII.");
        var fields = Encoding.ASCII.GetString(raw).Split(' ', 6);
        var opcode = fields[0];
        if (opcode.Length == 0 || opcode.Length > 12 || opcode.Any(c => c is < 'a' or > 'z'))
            throw new InvalidDataException("Invalid worker opcode.");
        var args = new string[fields.Length - 1];
        for (var i = 1; i < fields.Length; i++)
        {
            var f = fields[i];
            if (f == "-") { args[i - 1] = ""; continue; }
            if (f.Length == 0 || (f.Length & 1) != 0 || f.Any(c => !(c is >= '0' and <= '9' or >= 'a' and <= 'f')))
                throw new InvalidDataException("Invalid worker protocol hex field.");
            args[i - 1] = Utf8.GetString(Convert.FromHexString(f));
        }
        return (opcode, args);
    }

    internal void Reply(string status, IEnumerable<string> fields)
    {
        var response = new StringBuilder(status);
        var decoded = 0;
        foreach (var field in fields)
        {
            var bytes = Utf8.GetBytes(field);
            decoded += bytes.Length + 1; // include delimiters to bound the count of empty fields
            if (decoded > MaxDecodedResponse) throw new InvalidDataException("Worker query result exceeds its size limit; request smaller ranges.");
            response.Append(' ').Append(bytes.Length == 0 ? "-" : Convert.ToHexStringLower(bytes));
        }
        response.Append('\n');
        var data = Encoding.ASCII.GetBytes(response.ToString());
        output.WriteAsync(data.AsMemory(), cancellation).AsTask().WaitAsync(cancellation).GetAwaiter().GetResult();
        output.FlushAsync(cancellation).WaitAsync(cancellation).GetAwaiter().GetResult();
    }
}
