using System.Text;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// LoadFileAsync keeps the file in memory once, at its size when the stream tells it, and decodes the text from that buffer:
// it used to grow a MemoryStream by doubling, copy it to an array, then decode the array (two to three copies of the file).
public sealed class FileBufferTests
{
    private const int CellLength = 4_000_000;

    private static SpreadsheetImporter<ImportRow> Importer() =>
        new(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Name, c => c.Label("Name"))));

    private static long Allocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // The bytes LoadFileAsync allocates on top of what LoadText allocates for the same text: reading and decoding the file.
    private static long ReadingCost(Func<byte[], Stream> open)
    {
        var text = "Name\n" + new string('a', CellLength);
        var bytes = Encoding.UTF8.GetBytes(text);
        Importer().LoadText(text, "big.csv");                          // warm-up
        Importer().LoadFileAsync(open(bytes), "big.csv").GetAwaiter().GetResult();

        var parsing = Allocated(() => Importer().LoadText(text, "big.csv"));
        var importer = Importer();
        var loading = Allocated(() => importer.LoadFileAsync(open(bytes), "big.csv").GetAwaiter().GetResult());

        Assert.Equal(CellLength, importer.Value(0).Name!.Length);
        return loading - parsing;
    }

    [Fact]
    public void A_seekable_stream_is_buffered_once_at_its_size_and_decoded_from_the_buffer()
    {
        var cost = ReadingCost(bytes => new MemoryStream(bytes));

        // One buffer of the file (4 MB) and the decoded text (8 MB): 12 MB. Doubling, copying and decoding the copy took 20 MB.
        Assert.True(cost < 14_000_000, $"Reading the file allocated {cost:N0} bytes");
    }

    [Fact]
    public void A_stream_that_tells_its_length_without_seeking_is_buffered_once_too()
    {
        // A browser file stream (IBrowserFile.OpenReadStream) cannot seek but knows the size of the file.
        var cost = ReadingCost(bytes => new ForwardOnlyStream(bytes, tellsLength: true));

        Assert.True(cost < 14_000_000, $"Reading the file allocated {cost:N0} bytes");
    }

    [Fact]
    public async Task A_stream_that_does_not_tell_its_length_is_still_read_whole()
    {
        var importer = Importer();
        var bytes = Encoding.UTF8.GetBytes("Name\nAda\nGrace");

        await importer.LoadFileAsync(new ForwardOnlyStream(bytes, tellsLength: false), "people.csv", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["Ada", "Grace"], importer.AllRows.Select(r => r.Cells["Name"].Text));
    }

    [Fact]
    public async Task A_length_hint_larger_than_the_limit_is_refused_before_reading_and_a_wrong_hint_does_not_cut_the_file()
    {
        var bytes = Encoding.UTF8.GetBytes("Name\nAda\nGrace");

        await Assert.ThrowsAsync<InvalidDataException>(() => Importer().LoadFileAsync(new MemoryStream(new byte[2048]), "big.csv", maxBytes: 1024, cancellationToken: TestContext.Current.CancellationToken));
        var importer = Importer();
        await importer.LoadFileAsync(new ForwardOnlyStream(bytes, tellsLength: true, lengthHint: 3), "people.csv", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, importer.AllRows.Count);
    }

    private sealed class ForwardOnlyStream(byte[] bytes, bool tellsLength, long? lengthHint = null) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => tellsLength ? lengthHint ?? bytes.Length : throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var n = Math.Min(buffer.Length, bytes.Length - _position);
            bytes.AsSpan(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }

        // Completes at once, on the calling thread, so that the test counts what the read allocates.
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Read(buffer.Span));

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
