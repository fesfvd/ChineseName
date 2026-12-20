using System;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
#if !LEDGER_SIM
    internal static bool HasFoundedOrRestoredForBooks29(Actor actor)
    {
        if (actor?.data == null || actor.kingdom?.data == null || !_countries.TryGetValue(actor.kingdom.data.id, out CountryRecord country))
            return false;
        return country.Root()?.founderId == actor.data.id || country.Current()?.founderId == actor.data.id;
    }
#endif

    internal static bool RecordBook29(Book book, int generation, long cityId, long buildingId)
    {
        if (!WorldReady || ReadOnly || book?.data == null || book.data.id < 0 || _books29.ContainsKey(book.data.id))
            return false;

        BookRecord29 record = ObserveBook29(book, false);
        record.writtenYear = Date.getCurrentYear();
        record.authorGeneration = generation > 0 ? generation : -1;
        record.storageCityId = cityId;
        record.storageBuildingId = buildingId;
        RecordClanBook(book);
        return true;
    }

    internal static bool RecordBookRead29(Book book, long actorId, int previousReads)
    {
        if (!WorldReady || ReadOnly || book?.data == null || book.data.id < 0 || book.data.times_read <= previousReads)
            return false;
        if (_books29.TryGetValue(book.data.id, out BookRecord29 known)
            && (known.destroyed || book.data.times_read <= known.readCount)) return false;
        BookRecord29 record = known ?? ObserveBook29(book, true);

        record.readCount = Math.Max(record.readCount, book.data.times_read);
        bool first = actorId >= 0 && !record.readerIds.Contains(actorId);
        if (first) record.readerIds.Add(actorId);
        _historyRevision++;
        return first;
    }

    internal static void RecordBookLoss29(Book book)
    {
        if (!WorldReady || ReadOnly || book?.data == null || book.data.id < 0) return;
        BookRecord29 record = ObserveBook29(book, true);
        if (record.destroyed) return;
        record.destroyed = true;
        record.destroyedYear = Date.getCurrentYear();
        _historyRevision++;
    }

    private static void RefreshLegacyBooks29()
    {
        if (World.world?.books == null) return;
        foreach (Book book in World.world.books)
            if (book?.data != null && book.data.id >= 0 && !book.isRekt())
            {
                BookRecord29 record = ObserveBook29(book, true);
                if (book.data.times_read <= record.readCount || record.destroyed) continue;
                record.readCount = book.data.times_read;
                _historyRevision++;
            }
    }

    private static BookRecord29 ObserveBook29(Book book, bool legacy)
    {
        BookData data = book.data;
        if (_books29.TryGetValue(data.id, out BookRecord29 record)) return record;
        record = new BookRecord29
        {
            bookId = data.id,
            title = data.name ?? string.Empty,
            typeId = data.book_type ?? string.Empty,
            authorId = data.author_id,
            authorName = data.author_name ?? string.Empty,
            clanId = data.author_clan_id,
            kingdomId = data.author_kingdom_id,
            storageCityId = data.author_city_id,
            writtenYear = data.created_time > 0 ? Date.getYear(data.created_time) : -1,
            readCount = Math.Max(0, data.times_read),
            legacy = legacy
        };
        _books29.Add(data.id, record);
        _historyRevision++;
        return record;
    }
}
