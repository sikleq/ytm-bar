namespace YtmBar.Core;

/// <summary>Место карточки в сетке из двух колонок: строка, колонка и сколько колонок она занимает.</summary>
public readonly record struct CardSlot(int Row, int Column, int Span);

/// <summary>
/// Раскладка карточек вкладки настроек в две колонки (просьба владельца 09.11.2026: строки во всю ширину оставляли справа
/// пустоту). Широкая карточка занимает строку целиком; узкие встают парами; узкая без пары растягивается на всю строку.
/// </summary>
public static class CardGrid
{
    public static IReadOnlyList<CardSlot> Place(IReadOnlyList<bool> wide)
    {
        var slots = new CardSlot[wide.Count];
        var row = 0;
        int? pending = null;
        for (var i = 0; i < wide.Count; i++)
        {
            if (wide[i])
            {
                if (pending is { } alone)
                {
                    slots[alone] = new CardSlot(row++, 0, 2);
                    pending = null;
                }
                slots[i] = new CardSlot(row++, 0, 2);
            }
            else if (pending is { } left)
            {
                slots[left] = new CardSlot(row, 0, 1);
                slots[i] = new CardSlot(row++, 1, 1);
                pending = null;
            }
            else
            {
                pending = i;
            }
        }
        if (pending is { } last)
            slots[last] = new CardSlot(row, 0, 2);
        return slots;
    }
}
