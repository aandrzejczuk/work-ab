using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class WeeklyRoomCountTests
{
    [Test]
    public async Task Rooms_use_each_offices_current_week_and_preserve_filters()
    {
        using var app = new ApiFactory();
        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-03-30T04:30:00Z"));
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", "7");
        await using var db = app.Services.GetRequiredService<Db>().Open();
        await db.ExecuteAsync("DELETE FROM bookings");
        await InsertBooking(db, 1, "2026-03-30T03:59:59Z");
        await InsertBooking(db, 1, "2026-03-30T04:00:00Z");
        await InsertBooking(db, 1, "2026-04-06T03:59:59Z");
        await InsertBooking(db, 1, "2026-04-06T04:00:00Z");
        await InsertBooking(db, 1, "2026-03-31T12:00:00Z", "cancelled");
        await InsertBooking(db, 7, "2026-03-23T06:00:00Z");
        await InsertBooking(db, 7, "2026-03-30T04:59:59Z");
        await InsertBooking(db, 7, "2026-03-30T05:00:00Z");
        await InsertBooking(db, 8, "2026-03-24T12:00:00Z", "cancelled");

        AssertCounts(await GetRooms(client, "/rooms"),
            (1, 2), (2, 0), (3, 0), (4, 0), (5, 0), (7, 2), (8, 0), (9, 0));
        AssertCounts(await GetRooms(client, "/rooms?officeId=2"),
            (7, 2), (8, 0), (9, 0));
        AssertCounts(await GetRooms(client, "/rooms?equipment=PROJEKTOR"),
            (1, 2), (7, 2));
        AssertCounts(await GetRooms(client, "/rooms?officeId=2&equipment=PROJEKTOR"),
            (7, 2));

        var availability = await client.GetFromJsonAsync<JsonElement[]>(
            "/rooms/1/availability?date=2026-03-30"
        );
        Assert.That(availability, Is.Not.Empty);
        Assert.That(availability!.All(item => !item.TryGetProperty("weekly_booking_count", out _)), Is.True);
        var bookings = await client.GetFromJsonAsync<JsonElement[]>("/bookings?mine=true");
        Assert.That(bookings, Is.Not.Empty);
        Assert.That(bookings!.All(item => !item.TryGetProperty("weekly_booking_count", out _)), Is.True);
        using var adminResponse = await client.PostAsJsonAsync("/admin/rooms", new
        {
            officeId = 1, name = "Test", capacity = 1, hourlyRateMinor = 100, equipment = Array.Empty<string>(),
        });
        Assert.That(adminResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var adminRoom = await adminResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(adminRoom.TryGetProperty("weekly_booking_count", out _), Is.False);
    }

    [TestCase(1, "2026-03-23T05:00:00Z", "2026-03-30T04:00:00Z")]
    [TestCase(7, "2026-03-23T06:00:00Z", "2026-03-30T05:00:00Z")]
    public async Task Rooms_use_local_boundaries_across_daylight_saving_change(
        int roomId, string startText, string endText
    )
    {
        using var app = new ApiFactory();
        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-03-29T12:00:00Z"));
        using var client = app.CreateClient();
        await using var db = app.Services.GetRequiredService<Db>().Open();
        await db.ExecuteAsync("DELETE FROM bookings");
        var start = DateTimeOffset.Parse(startText);
        var end = DateTimeOffset.Parse(endText);
        await InsertBooking(db, roomId, start.AddSeconds(-1).ToString("O"));
        await InsertBooking(db, roomId, start.ToString("O"));
        await InsertBooking(db, roomId, end.AddSeconds(-1).ToString("O"));
        await InsertBooking(db, roomId, end.ToString("O"));

        var rooms = await GetRooms(client, "/rooms");
        Assert.That(rooms.Single(r => r.GetProperty("id").GetInt32() == roomId)
            .GetProperty("weekly_booking_count").GetInt32(), Is.EqualTo(2));
    }

    [TestCase("2026-11-30T04:59:59Z", 0)]
    [TestCase("2026-11-30T05:00:00Z", 1)]
    public async Task Rooms_switch_weeks_at_monday_six_local_time(string now, int expected)
    {
        using var app = new ApiFactory();
        app.Clock.AdjustTime(DateTimeOffset.Parse(now));
        using var client = app.CreateClient();
        await using var db = app.Services.GetRequiredService<Db>().Open();
        await db.ExecuteAsync("DELETE FROM bookings");
        await InsertBooking(db, 1, "2026-11-30T05:00:00Z");

        var rooms = await GetRooms(client, "/rooms?officeId=1");
        Assert.That(rooms.Single(r => r.GetProperty("id").GetInt32() == 1)
            .GetProperty("weekly_booking_count").GetInt32(), Is.EqualTo(expected));
    }

    [TestCase("2026-03-30T03:59:59Z", 0)]
    [TestCase("2026-03-30T03:59:59.9999999Z", 0)]
    [TestCase("2026-03-30T04:00:00Z", 1)]
    [TestCase("2026-03-30T04:00:00+00:00", 1)]
    [TestCase("2026-04-06T03:59:59Z", 1)]
    [TestCase("2026-04-06T03:59:59.9999999Z", 1)]
    [TestCase("2026-04-06T04:00:00Z", 0)]
    [TestCase("2026-04-06T04:00:00+00:00", 0)]
    [TestCase("2026-03-30 04:00:00", 1)]
    [TestCase("2026-04-06 04:00:00", 0)]
    public async Task Rooms_compare_each_stored_timestamp_to_week_boundaries(string start, int expected)
    {
        using var app = new ApiFactory();
        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-03-30T12:00:00Z"));
        using var client = app.CreateClient();
        await using var db = app.Services.GetRequiredService<Db>().Open();
        await db.ExecuteAsync("DELETE FROM bookings");
        await db.ExecuteAsync(
            "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                + "starts_at_utc,ends_at_utc,status,cost_minor,created_at_utc) "
                + "VALUES(1,7,1,'test',1,@start,'2026-04-07T00:00:00Z','confirmed',0,"
                + "'2026-03-01T00:00:00Z')",
            new { start }
        );

        var rooms = await GetRooms(client, "/rooms?officeId=1");
        Assert.That(rooms.Single(r => r.GetProperty("id").GetInt32() == 1)
            .GetProperty("weekly_booking_count").GetInt32(), Is.EqualTo(expected), start);
    }

    private static async Task InsertBooking(
        Microsoft.Data.Sqlite.SqliteConnection db, int roomId, string start, string status = "confirmed"
    )
    {
        var startUtc = DateTimeOffset.Parse(start).UtcDateTime;
        await db.ExecuteAsync(
            "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                + "starts_at_utc,ends_at_utc,status,cost_minor,created_at_utc) "
                + "VALUES(@roomId,7,1,'test',1,@start,@end,@status,0,@created)",
            new { roomId, start = startUtc, end = startUtc.AddHours(1), status, created = startUtc.AddDays(-1) }
        );
    }

    private static async Task<JsonElement[]> GetRooms(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<JsonElement[]>(path))!;

    private static void AssertCounts(JsonElement[] rooms, params (int id, int count)[] expected)
    {
        var actual = rooms.ToDictionary(
            r => r.GetProperty("id").GetInt32(),
            r => r.GetProperty("weekly_booking_count").GetInt32()
        );
        Assert.That(actual, Is.EquivalentTo(expected.ToDictionary(x => x.id, x => x.count)));
    }
}
