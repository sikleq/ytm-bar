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
/// </summary>
public sealed record BlockTheme(bool Glass, TintLevel Tint, FillLevel Fill, CornerStyle Corners, bool Sheen, bool Edge, bool Motion)
{
    /// <summary>Выше половины высоты блока (40) скруглять нечего: это уже капсула.</summary>
    private const double CapsuleRadius = 20;

    public static BlockTheme From(AppSettings s) => s.GlassWidgets
        ? new BlockTheme(true, s.GlassTint, s.GlassFill, s.GlassCorners, s.GlassSheen, s.GlassEdge, s.GlassMotion)
        : new BlockTheme(false, s.StandardTint, s.StandardFill, s.StandardCorners, Sheen: false, Edge: false, Motion: false);

    /// <summary>Непрозрачность оттенка на левом и правом краю блока; null: без оттенка.</summary>
    public (byte Left, byte Right)? TintAlpha => Tint switch
    {
        TintLevel.Weak => (0x1C, 0x08),
        TintLevel.Medium => (0x4A, 0x14),
        TintLevel.Strong => (0x7A, 0x28),
        _ => null,
    };

    /// <summary>
    /// Основа заливки. Ненулевая при любой настройке: прозрачные пиксели прозрачного окна пропускают мышь.
    /// Стекло прозрачнее: его форму держат блик и контур. Стандартная «средняя» совпадает с прежним плоским видом.
    /// </summary>
    public byte FillAlpha => (Glass, Fill) switch
    {
        // У стекла настройка — толщина, а не мутность: середина почти прозрачна при любой (см. GlassBody). Раньше заливка росла
        // до 0x18, и «плотное» стекло было просто мутнее (владелец, 09.11.2026).
        (true, FillLevel.Light) => 0x02,
        (true, FillLevel.Medium) => 0x04,
        (true, _) => 0x07,
        (false, FillLevel.Light) => 0x0A,
        (false, FillLevel.Medium) => 0x12,
        (false, _) => 0x24,
    };

    /// <summary>
    /// Толщина стекла. Толстое стекло преломляет больше света у краёв: полосы света у верхнего и нижнего края ярче
    /// (<c>Rim</c>) и шире (<c>Band</c> — доля высоты блока), блик и контур сильнее (<c>Light</c> — множитель их яркости).
    /// </summary>
    public (byte Rim, double Band, double Light) GlassBody => Fill switch
    {
        FillLevel.Light => (0x0C, 0.16, 0.75),
        FillLevel.Medium => (0x1C, 0.24, 1.0),
        _ => (0x30, 0.32, 1.35),
    };

    public double Radius => Corners switch
    {
        CornerStyle.Small => 6,
        CornerStyle.Medium => 9,
        _ => CapsuleRadius,
    };

    /// <summary>Скругление обложки вторит блоку; в капсуле обложка почти круглая.</summary>
    public double CoverRadius => Corners switch
    {
        CornerStyle.Small => 5,
        CornerStyle.Medium => 6,
        _ => 16,
    };

    /// <summary>Отступ кнопок и текста от края: на сильном скруглении они садились бы на дугу.</summary>
    public double ContentInset => Corners switch
    {
        CornerStyle.Small => 2,
        CornerStyle.Medium => 3,
        _ => 6,
    };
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
