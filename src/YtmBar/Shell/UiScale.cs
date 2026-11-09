using System.Windows;

namespace YtmBar.Shell;

/// <summary>
/// Общая шкала оформления окон программы: два скругления и четыре размера текста. Те же скругления для XAML —
/// ресурсы <c>RadiusButton</c> и <c>RadiusCard</c> в <c>Menus.xaml</c>. «Таблетки» и круглые кнопки сюда не входят:
/// их радиус — половина высоты. Блоки на панели задач скругляет выбранная тема (<see cref="Core.BlockTheme"/>).
/// </summary>
public static class UiScale
{
    public const double ButtonRadius = 4;
    public const double CardRadius = 8;

    public static readonly CornerRadius Button = new(ButtonRadius);
    public static readonly CornerRadius Card = new(CardRadius);

    public const double Small = 12;
    public const double Body = 14;
    public const double Title = 20;
    public const double Display = 28;
}
