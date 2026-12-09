using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportsCenter.Api.Controllers;
using SportsCenter.Api.Data;
using SportsCenter.Api.Models;

namespace SportsCenter.Tests;

/// <summary>Містить тести перевірок доступності аудиторій і тренерів у розкладі.</summary>
public class ScheduleControllerTests
{
    private static readonly DateTime Day = new(2026, 12, 1);

    /// <summary>Створює ізольовану базу в пам'яті з одним видом заняття тривалістю 60 хвилин.</summary>
    /// <returns>Контекст бази даних для тесту.</returns>
    private static async Task<SportsCenterDbContext> CreateContextAsync()
    {
        var options = new DbContextOptionsBuilder<SportsCenterDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new SportsCenterDbContext(options);
        context.ActivityTypes.Add(new ActivityType { Id = 1, Name = "Yoga", DurationMinutes = 60, MaxParticipants = 15 });
        await context.SaveChangesAsync();
        return context;
    }

    /// <summary>Створює заняття виду «Yoga» з указаними параметрами.</summary>
    private static ClassSession Session(int hour, int minute, string room, string trainer) => new()
    {
        Date = Day,
        Time = new TimeSpan(hour, minute, 0),
        Room = room,
        TrainerName = trainer,
        ActivityTypeId = 1,
        Capacity = 10
    };

    /// <summary>Перевіряє, що розклад повертає лише заняття за датою у хронологічному порядку.</summary>
    [Fact]
    public async Task GetByDate_ReturnsSessionsForDateOrderedByTime()
    {
        await using var context = await CreateContextAsync();
        context.ClassSessions.AddRange(
            Session(11, 0, "Зал 2", "Іван"),
            Session(9, 0, "Зал 1", "Олег"),
            new ClassSession
            {
                Date = Day.AddDays(1),
                Time = new TimeSpan(10, 0, 0),
                ActivityTypeId = 1,
                Room = "Зал 3",
                TrainerName = "Марія",
                Capacity = 10
            });
        await context.SaveChangesAsync();
        context.Registrations.AddRange(
            new Registration { ClassSessionId = context.ClassSessions.Local.First(session => session.Time.Hours == 9).Id, VisitorName = "A" },
            new Registration { ClassSessionId = context.ClassSessions.Local.First(session => session.Time.Hours == 9).Id, VisitorName = "B" });
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(Day);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var sessions = Assert.IsAssignableFrom<IEnumerable<object>>(okResult.Value);
        var orderedSessions = sessions.ToArray();
        Assert.Equal(2, orderedSessions.Length);
        Assert.True(ReadProperty<int>(orderedSessions[0], "Id") > 0);
        Assert.Equal(Day, ReadProperty<DateTime>(orderedSessions[0], "Date"));
        Assert.Equal(new TimeSpan(9, 0, 0), ReadProperty<TimeSpan>(orderedSessions[0], "Time"));
        Assert.Equal(new TimeSpan(11, 0, 0), ReadProperty<TimeSpan>(orderedSessions[1], "Time"));
        Assert.Equal("Yoga", ReadProperty<string>(orderedSessions[0], "ActivityTypeName"));
        Assert.Equal("Олег", ReadProperty<string>(orderedSessions[0], "TrainerName"));
        Assert.Equal("Зал 1", ReadProperty<string>(orderedSessions[0], "Room"));
        Assert.Equal(10, ReadProperty<int>(orderedSessions[0], "Capacity"));
        Assert.Equal(SessionStatus.Scheduled, ReadProperty<string>(orderedSessions[0], "Status"));
        Assert.Equal(2, ReadProperty<int>(orderedSessions[0], "RegisteredCount"));
        Assert.Equal(8, ReadProperty<int>(orderedSessions[0], "FreeSpots"));
    }

    /// <summary>Перевіряє, що заняття з Date, яке містить час, повертається для відповідного календарного дня.</summary>
    [Fact]
    public async Task GetByDate_ReturnsSession_WhenSessionDateContainsTimeComponent()
    {
        await using var context = await CreateContextAsync();
        context.ClassSessions.Add(new ClassSession
        {
            Date = new DateTime(2026, 12, 1, 10, 0, 0),
            Time = new TimeSpan(10, 0, 0),
            ActivityTypeId = 1,
            Room = "Зал 1",
            TrainerName = "Олег",
            Capacity = 10
        });
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(Day);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var scheduleItems = Assert.IsAssignableFrom<IEnumerable<object>>(okResult.Value);
        var item = Assert.Single(scheduleItems);
        Assert.Equal(new DateTime(2026, 12, 1, 10, 0, 0), ReadProperty<DateTime>(item, "Date"));
    }

    /// <summary>Перевіряє, що скасоване заняття не має вільних місць у відповіді розкладу.</summary>
    [Fact]
    public async Task GetByDate_ReturnsZeroFreeSpots_WhenSessionIsCancelled()
    {
        await using var context = await CreateContextAsync();
        var session = Session(10, 0, "Зал 1", "Олег");
        session.Status = SessionStatus.Cancelled;
        context.ClassSessions.Add(session);
        await context.SaveChangesAsync();
        context.Registrations.Add(new Registration
        {
            ClassSessionId = session.Id,
            VisitorName = "A"
        });
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(Day);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var scheduleItems = Assert.IsAssignableFrom<IEnumerable<object>>(okResult.Value);
        var item = Assert.Single(scheduleItems);
        Assert.Equal(SessionStatus.Cancelled, ReadProperty<string>(item, "Status"));
        Assert.Equal(1, ReadProperty<int>(item, "RegisteredCount"));
        Assert.Equal(0, ReadProperty<int>(item, "FreeSpots"));
    }

    /// <summary>Перевіряє, що кількість вільних місць не стає від'ємною.</summary>
    [Fact]
    public async Task GetByDate_ClampsFreeSpotsToZero_WhenRegistrationsExceedCapacity()
    {
        await using var context = await CreateContextAsync();
        var session = Session(10, 0, "Зал 1", "Олег");
        session.Capacity = 1;
        context.ClassSessions.Add(session);
        await context.SaveChangesAsync();
        context.Registrations.AddRange(
            new Registration { ClassSessionId = session.Id, VisitorName = "A" },
            new Registration { ClassSessionId = session.Id, VisitorName = "B" });
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(Day);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var scheduleItems = Assert.IsAssignableFrom<IEnumerable<object>>(okResult.Value);
        var item = Assert.Single(scheduleItems);
        Assert.Equal(2, ReadProperty<int>(item, "RegisteredCount"));
        Assert.Equal(0, ReadProperty<int>(item, "FreeSpots"));
    }

    /// <summary>Перевіряє, що для дати без занять повертається порожній список.</summary>
    [Fact]
    public async Task GetByDate_ReturnsEmptyList_WhenNoSessionsExistOnDate()
    {
        await using var context = await CreateContextAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(Day);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var sessions = Assert.IsAssignableFrom<IEnumerable<object>>(okResult.Value);
        Assert.Empty(sessions);
    }

    /// <summary>Перевіряє, що відсутня дата повертає помилку запиту українською мовою.</summary>
    [Fact]
    public async Task GetByDate_ReturnsBadRequest_WhenDateIsMissing()
    {
        await using var context = await CreateContextAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(null);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Параметр date є обов’язковим.", badRequestResult.Value);
    }

    /// <summary>Перевіряє, що максимальна дата повертає помилку запиту українською мовою.</summary>
    [Fact]
    public async Task GetByDate_ReturnsBadRequest_WhenDateIsMaxValue()
    {
        await using var context = await CreateContextAsync();
        var controller = new ScheduleController(context);

        var result = await controller.GetByDate(new DateTime(9999, 12, 31));

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Дата 9999-12-31 не підтримується для перегляду розкладу.", badRequestResult.Value);
    }

    /// <summary>Перевіряє, що заняття не додається до зайнятої аудиторії.</summary>
    [Fact]
    public async Task Post_ReturnsBadRequest_WhenRoomIsOccupied()
    {
        await using var context = await CreateContextAsync();
        context.ClassSessions.Add(Session(10, 0, "Зал 1", "Олег"));
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.Post(Session(10, 0, "Зал 1", "Іван"));

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Аудиторія вже зайнята на цей час.", badRequestResult.Value);
    }

    /// <summary>Перевіряє, що заняття не додається, якщо тренер уже зайнятий.</summary>
    [Fact]
    public async Task Post_ReturnsBadRequest_WhenTrainerIsBusy()
    {
        await using var context = await CreateContextAsync();
        context.ClassSessions.Add(Session(10, 0, "Зал 1", "Олег"));
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.Post(Session(10, 0, "Зал 2", "Олег"));

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Тренер вже проводить заняття в цей час.", badRequestResult.Value);
    }

    /// <summary>Перевіряє, що заняття, яке починається посеред іншого, вважається конфліктом.</summary>
    [Fact]
    public async Task Post_ReturnsBadRequest_WhenSessionsOverlapInTime()
    {
        await using var context = await CreateContextAsync();
        context.ClassSessions.Add(Session(10, 0, "Зал 1", "Олег")); // 10:00–11:00
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.Post(Session(10, 30, "Зал 1", "Іван")); // 10:30–11:30

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Аудиторія вже зайнята на цей час.", badRequestResult.Value);
    }

    /// <summary>Перевіряє, що заняття можна поставити одразу після завершення попереднього.</summary>
    [Fact]
    public async Task Post_ReturnsCreated_WhenSessionStartsAfterPreviousEnds()
    {
        await using var context = await CreateContextAsync();
        context.ClassSessions.Add(Session(10, 0, "Зал 1", "Олег")); // 10:00–11:00
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.Post(Session(11, 0, "Зал 1", "Олег"));

        Assert.IsType<CreatedResult>(result);
    }

    /// <summary>Перевіряє, що скасоване заняття не блокує аудиторію і тренера.</summary>
    [Fact]
    public async Task Post_ReturnsCreated_WhenConflictingSessionIsCancelled()
    {
        await using var context = await CreateContextAsync();
        var cancelled = Session(10, 0, "Зал 1", "Олег");
        cancelled.Status = SessionStatus.Cancelled;
        context.ClassSessions.Add(cancelled);
        await context.SaveChangesAsync();
        var controller = new ScheduleController(context);

        var result = await controller.Post(Session(10, 0, "Зал 1", "Олег"));

        Assert.IsType<CreatedResult>(result);
    }

    /// <summary>Перевіряє, що не можна створити заняття неіснуючого виду.</summary>
    [Fact]
    public async Task Post_ReturnsBadRequest_WhenActivityTypeDoesNotExist()
    {
        await using var context = await CreateContextAsync();
        var controller = new ScheduleController(context);
        var session = Session(10, 0, "Зал 1", "Олег");
        session.ActivityTypeId = 99;

        var result = await controller.Post(session);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.False(await context.ClassSessions.AnyAsync());
    }

    /// <summary>Перевіряє, що без указаної місткості заняття бере ліміт місць із виду заняття.</summary>
    [Fact]
    public async Task Post_UsesActivityTypeLimit_WhenCapacityIsNotSet()
    {
        await using var context = await CreateContextAsync();
        var controller = new ScheduleController(context);
        var session = Session(10, 0, "Зал 1", "Олег");
        session.Capacity = 0;

        var result = await controller.Post(session);

        Assert.IsType<CreatedResult>(result);
        var saved = await context.ClassSessions.SingleAsync();
        Assert.Equal(15, saved.Capacity);
    }

    private static T ReadProperty<T>(object source, string name)
    {
        var property = source.GetType().GetProperty(name);
        Assert.NotNull(property);
        return Assert.IsType<T>(property!.GetValue(source));
    }
}
