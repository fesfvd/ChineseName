using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.debug;

internal sealed class BookArchive29
{
    public List<BookRecord29> books = new List<BookRecord29>();
}

internal sealed class BookRecord29
{
    public long bookId = -1;
    public string title = string.Empty;
    public string typeId = string.Empty;
    public long authorId = -1;
    public string authorName = string.Empty;
    public long clanId = -1;
    public long kingdomId = -1;
    public int writtenYear = -1;
    public int authorGeneration = -1;
    public long storageCityId = -1;
    public long storageBuildingId = -1;
    public int readCount;
    public List<long> readerIds = new List<long>();
    public bool destroyed;
    public int destroyedYear = -1;
    public bool legacy;

    internal BookRecord29 Copy()
    {
        var copy = (BookRecord29)MemberwiseClone();
        copy.readerIds = readerIds?.Where(id => id >= 0).Distinct().ToList() ?? new List<long>();
        return copy;
    }
}

internal static partial class LineageLedger
{
    private static readonly Dictionary<long, BookRecord29> _books29 = new Dictionary<long, BookRecord29>();

    internal static BookArchive29 CaptureBooks29() => new BookArchive29
    {
        books = _books29.Values.OrderBy(book => book.bookId).Select(book => book.Copy()).ToList()
    };

    internal static void RestoreBooks29(BookArchive29 data)
    {
        _books29.Clear();
        if (data?.books == null) return;
        foreach (BookRecord29 book in data.books)
            if (book != null && book.bookId >= 0 && !_books29.ContainsKey(book.bookId))
                _books29.Add(book.bookId, book.Copy());
    }

    internal static IReadOnlyList<BookRecord29> GetBooksByAuthor29(long actorId) =>
        actorId < 0 ? System.Array.Empty<BookRecord29>() : SelectBooks29(book => book.authorId == actorId);

    internal static IReadOnlyList<BookRecord29> GetBooksByClan29(long clanId) =>
        clanId < 0 ? System.Array.Empty<BookRecord29>() : SelectBooks29(book => book.clanId == clanId);

    internal static IReadOnlyList<BookRecord29> GetBooksByKingdom29(long kingdomId) =>
        kingdomId < 0 ? System.Array.Empty<BookRecord29>() : SelectBooks29(book => book.kingdomId == kingdomId);

    private static IReadOnlyList<BookRecord29> SelectBooks29(System.Func<BookRecord29, bool> predicate) =>
        _books29.Values.Where(predicate).OrderBy(book => book.writtenYear).ThenBy(book => book.bookId)
            .Select(book => book.Copy()).ToList().AsReadOnly();
}
