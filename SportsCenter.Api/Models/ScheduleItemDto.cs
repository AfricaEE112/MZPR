namespace SportsCenter.Api.Models;

/// <summary>Містить заняття розкладу та відомості про доступність місць.</summary>
public class ScheduleItemDto
{
    /// <summary>Отримує або задає унікальний ідентифікатор заняття.</summary>
    public int Id { get; set; }

    /// <summary>Отримує або задає дату проведення заняття.</summary>
    public DateTime Date { get; set; }

    /// <summary>Отримує або задає час початку заняття.</summary>
    public TimeSpan Time { get; set; }

    /// <summary>Отримує або задає назву виду заняття.</summary>
    public string ActivityTypeName { get; set; } = string.Empty;

    /// <summary>Отримує або задає ім'я тренера.</summary>
    public string TrainerName { get; set; } = string.Empty;

    /// <summary>Отримує або задає назву аудиторії.</summary>
    public string Room { get; set; } = string.Empty;

    /// <summary>Отримує або задає місткість заняття.</summary>
    public int Capacity { get; set; }

    /// <summary>Отримує або задає стан заняття.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Отримує або задає кількість реєстрацій на заняття.</summary>
    public int RegisteredCount { get; set; }

    /// <summary>Отримує або задає кількість вільних місць.</summary>
    public int FreeSpots { get; set; }
}
