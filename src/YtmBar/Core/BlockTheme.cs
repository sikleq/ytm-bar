namespace YtmBar.Core;

/// <summary>Насколько заметен оттенок обложки на блоках панели задач.</summary>
public enum TintLevel
{
    Off,
    Weak,
    Medium,
    Strong,
}

/// <summary>Плотность заливки блока.</summary>
public enum FillLevel
{
    Light,
    Medium,
    Strong,
}

/// <summary>Скругление углов блока.</summary>
public enum CornerStyle
{
    Small,
    Medium,
    Capsule,
}

/// <summary>
/// Что рисовать на блоках панели задач при выбранной теме: стеклянной или стандартной. У каждой темы свои настройки,
/// и они не сбрасываются при переключении. Здесь только числа: кисти собирает <c>Shell/BlockLook</c>.
/// <c>Tint</c> и <c>Fill</c> — 0–100, <c>CornerRadius</c> — точки (<see cref="Tuning"/>); между прежними вариантами
/// значения идут прямыми, в самих вариантах совпадают с прежними.
/// </summary>
/// <c>Lava</c> — насколько видна лава под блоком (0–100), 0 — лавы нет; лава включается у каждой темы своим выключателем.
public sealed record BlockTheme(bool Glass, double Tint, double Fill, double CornerRadius, bool Sheen, bool Edge, bool Motion, double Lava = 0)
{
    public static BlockTheme From(AppSettings s) => s.GlassWidgets
        ? new BlockTheme(true, 0, Tuning.Fill(s, true), Tuning.Radius(s, true), s.GlassSheen, s.GlassEdge, s.GlassMotion,
            s.GlassLava ? Tuning.LavaVisibility(s) : 0)
        : new BlockTheme(false, Tuning.Tint(s, false), Tuning.Fill(s, false), Tuning.Radius(s, false), Sheen: false, Edge: false,
            Motion: s.GlassMotion, s.StandardLava ? Tuning.LavaVisibility(s) : 0);

    /// <summary>Непрозрачность оттенка на левом и правом краю блока; null: без оттенка.</summary>
    public (byte Left, byte Right)? TintAlpha => Tint < 0.5
        ? null
        : ((byte)Math.Round(Tuning.Lerp(Tint, (0, 0x06), (33, 0x1C), (67, 0x4A), (100, 0x7A))),
           (byte)Math.Round(Tuning.Lerp(Tint, (0, 0x02), (33, 0x08), (67, 0x14), (100, 0x28))));

    /// <summary>
    /// Основа заливки. Ненулевая при любой настройке: прозрачные пиксели прозрачного окна пропускают мышь.
    /// Стекло прозрачнее: его форму держат блик и контур. Стандартная «средняя» совпадает с прежним плоским видом.
    /// </summary>
    // У стекла настройка — толщина, а не мутность: середина почти прозрачна при любой (см. GlassBody). Раньше заливка росла
    // до 0x18, и «плотное» стекло было просто мутнее (владелец, 09.11.2026).
    public byte FillAlpha => (byte)Math.Round(Glass
        ? Tuning.Lerp(Fill, (0, 0x02), (50, 0x04), (100, 0x07))
        : Tuning.Lerp(Fill, (0, 0x0A), (50, 0x12), (100, 0x24)));

    /// <summary>
    /// Толщина стекла. Толстое стекло преломляет больше света у краёв: полосы света у верхнего и нижнего края ярче
    /// (<c>Rim</c>) и шире (<c>Band</c> — доля высоты блока), блик и контур сильнее (<c>Light</c> — множитель их яркости).
    /// </summary>
    public (byte Rim, double Band, double Light) GlassBody => (
        (byte)Math.Round(Tuning.Lerp(Fill, (0, 0x0C), (50, 0x1C), (100, 0x30))),
        Tuning.Lerp(Fill, (0, 0.16), (50, 0.24), (100, 0.32)),
        Tuning.Lerp(Fill, (0, 0.75), (50, 1.0), (100, 1.35)));

    public double Radius => CornerRadius;

    /// <summary>Скругление обложки вторит блоку; в капсуле обложка почти круглая.</summary>
    public double CoverRadius => Tuning.Lerp(CornerRadius, (Tuning.RadiusMin, 2), (6, 4), (9, 4), (Tuning.RadiusCapsule, 16));

    /// <summary>Отступ кнопок и текста от края: на сильном скруглении они садились бы на дугу.</summary>
    public double ContentInset => Tuning.Lerp(CornerRadius, (Tuning.RadiusMin, 1), (6, 2), (9, 3), (Tuning.RadiusCapsule, 6));
}

/// <summary>Что записал установщик: выбранная тема для первого запуска после установки.</summary>
public static class InstallTheme
{
    public const string FileName = "install-theme.txt";

    /// <summary>true: стеклянная, false: стандартная, null: файл испорчен, тему не менять.</summary>
    public static bool? ParseGlass(string text) => text.Trim().ToLowerInvariant() switch
    {
        "glass" => true,
        "standard" => false,
        _ => null,
    };
}
