using UnityEngine;

/// <summary>
/// Жанр книги. От него зависят подпись на титульной странице и цвет жанровой метки;
/// текст и оформление конкретной книги задаёт <see cref="BookDefinition"/>.
/// </summary>
public enum BookGenre
{
    DaoTreatise = 0,
    WuxiaChronicle = 1,
    Poetry = 2,
    ComedyPlay = 3,
    AlchemyManual = 4,
    Folklore = 5,
    ForbiddenChronicle = 6
}

/// <summary>Русские названия и цвета жанров для интерфейса читалки.</summary>
public static class BookGenreInfo
{
    public const int Count = 7;

    public static string GetDisplayName(BookGenre genre)
    {
        switch (genre)
        {
            case BookGenre.DaoTreatise: return "Трактат о Дао";
            case BookGenre.WuxiaChronicle: return "Хроника уся";
            case BookGenre.Poetry: return "Поэзия";
            case BookGenre.ComedyPlay: return "Комедийная пьеса";
            case BookGenre.AlchemyManual: return "Травник и алхимия";
            case BookGenre.Folklore: return "Народная сказка";
            case BookGenre.ForbiddenChronicle: return "Запретная хроника";
            default: return genre.ToString();
        }
    }

    /// <summary>Тёмный цвет чернил для жанровой метки на пергаменте.</summary>
    public static Color GetInkColor(BookGenre genre)
    {
        switch (genre)
        {
            case BookGenre.DaoTreatise: return Hex("#2F5D50");
            case BookGenre.WuxiaChronicle: return Hex("#2F4E6B");
            case BookGenre.Poetry: return Hex("#456773");
            case BookGenre.ComedyPlay: return Hex("#8A3A2E");
            case BookGenre.AlchemyManual: return Hex("#52652F");
            case BookGenre.Folklore: return Hex("#8A5526");
            case BookGenre.ForbiddenChronicle: return Hex("#5E1F2C");
            default: return Hex("#4A3A2B");
        }
    }

    private static Color Hex(string html)
    {
        return ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.black;
    }
}
