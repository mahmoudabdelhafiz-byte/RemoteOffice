using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RemoteOffice.Connectors.Webhooks;
using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;
using RemoteOffice.Realtime.Media;
using RemoteOffice.Realtime.Presence;

namespace RemoteOffice.UnitTests;

public class WorkHoursTests
{
    [Fact]
    public void Respects_time_zone_and_work_days()
    {
        // 07:00 UTC on Sunday = 10:00 in Riyadh, a work day in a Sunday-Thursday week.
        var hours = new WorkHours(new TimeOnly(9, 0), new TimeOnly(17, 0), WorkHours.SundayToThursday, "Asia/Riyadh");
        Assert.True(hours.IsWorkingAt(new DateTimeOffset(2026, 12, 13, 7, 0, 0, TimeSpan.Zero)));
        Assert.False(hours.IsWorkingAt(new DateTimeOffset(2026, 12, 13, 15, 0, 0, TimeSpan.Zero))); // 18:00 local
        Assert.False(hours.IsWorkingAt(new DateTimeOffset(2026, 12, 18, 7, 0, 0, TimeSpan.Zero)));  // Friday
    }

    [Fact]
    public void Supports_shifts_across_midnight()
    {
        var night = new WorkHours(new TimeOnly(22, 0), new TimeOnly(6, 0), WorkHours.EveryDay, "UTC");
        Assert.True(night.IsWorkingAt(new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero)));
        Assert.True(night.IsWorkingAt(new DateTimeOffset(2026, 12, 13, 3, 0, 0, TimeSpan.Zero)));
        Assert.False(night.IsWorkingAt(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Unknown_time_zone_falls_back_to_utc() =>
        Assert.Equal(TimeZoneInfo.Utc, WorkHours.ResolveZone("Not/AZone"));
}

public class DecorRulesTests
{
    private static readonly Dictionary<string, DecorItem> Catalog = new()
    {
        ["plant"] = new DecorItem { Key = "plant", Name = "Plant", SlotType = SlotType.Floor, Variants = "white,black" },
        ["frame"] = new DecorItem { Key = "frame", Name = "Frame", SlotType = SlotType.Wall, AcceptsImage = true },
        ["shelf"] = new DecorItem { Key = "shelf", Name = "Shelf", SlotType = SlotType.Floor, AcceptsLink = true },
        ["off"] = new DecorItem { Key = "off", Name = "Off", SlotType = SlotType.Floor, IsEnabled = false },
    };

    private static DecorPlacement P(string key, SlotType slot, int index, string? variant = null, Guid? asset = null, string? link = null) =>
        new(key, slot, index, 0, variant, asset, link, null);

    [Fact]
    public void Valid_layout_has_no_errors() =>
        Assert.Empty(DecorRules.Validate([P("plant", SlotType.Floor, 0, "white"), P("frame", SlotType.Wall, 3, asset: Guid.NewGuid()),
            P("shelf", SlotType.Floor, 5, link: "https://example.com/book")], Catalog, uploadsAllowed: true));

    [Fact]
    public void Rejects_wrong_slot_type_bad_index_and_duplicates()
    {
        Assert.NotEmpty(DecorRules.Validate([P("plant", SlotType.Wall, 0)], Catalog, true));
        Assert.NotEmpty(DecorRules.Validate([P("plant", SlotType.Floor, 6)], Catalog, true));
        Assert.NotEmpty(DecorRules.Validate([P("plant", SlotType.Floor, 1), P("shelf", SlotType.Floor, 1)], Catalog, true));
    }

    [Fact]
    public void Rejects_disabled_items_unknown_variants_and_unsafe_links()
    {
        Assert.NotEmpty(DecorRules.Validate([P("off", SlotType.Floor, 0)], Catalog, true));
        Assert.NotEmpty(DecorRules.Validate([P("plant", SlotType.Floor, 0, "pink")], Catalog, true));
        Assert.NotEmpty(DecorRules.Validate([P("shelf", SlotType.Floor, 0, link: "javascript:alert(1)")], Catalog, true));
        Assert.NotEmpty(DecorRules.Validate([P("shelf", SlotType.Floor, 0, link: "http://plain.example.com")], Catalog, true));
    }

    [Fact]
    public void Images_need_an_image_item_and_uploads_turned_on()
    {
        Assert.NotEmpty(DecorRules.Validate([P("plant", SlotType.Floor, 0, asset: Guid.NewGuid())], Catalog, true));
        Assert.NotEmpty(DecorRules.Validate([P("frame", SlotType.Wall, 0, asset: Guid.NewGuid())], Catalog, uploadsAllowed: false));
    }

    [Theory]
    [InlineData("#a1b2c3", true)]
    [InlineData("#A1B2C3", true)]
    [InlineData("red", false)]
    [InlineData("#12345", false)]
    public void Colours_must_be_hex(string color, bool valid) => Assert.Equal(valid, DecorRules.IsValidColor(color));
}

public class WebhookSignatureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Signed_body_verifies()
    {
        var header = WebhookSignature.Sign("secret", "{\"a\":1}", Now);
        Assert.True(WebhookSignature.Verify("secret", "{\"a\":1}", header, Now.AddSeconds(30)));
    }

    [Fact]
    public void Tampered_body_wrong_secret_or_old_timestamp_fail()
    {
        var header = WebhookSignature.Sign("secret", "{\"a\":1}", Now);
        Assert.False(WebhookSignature.Verify("secret", "{\"a\":2}", header, Now));
        Assert.False(WebhookSignature.Verify("other", "{\"a\":1}", header, Now));
        Assert.False(WebhookSignature.Verify("secret", "{\"a\":1}", header, Now.AddMinutes(6)));
        Assert.False(WebhookSignature.Verify("secret", "{\"a\":1}", null, Now));
    }
}

public class LiveKitTokenTests
{
    [Fact]
    public void Token_carries_room_grant_and_identity()
    {
        var options = Options.Create(new LiveKitOptions { ApiKey = "key", ApiSecret = new string('s', 40) });
        var service = new LiveKitTokenService(options, TimeProvider.System);
        var userId = Guid.NewGuid();

        var token = service.CreateJoinToken("room-1", userId, "Sara");
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);

        using var payload = JsonDocument.Parse(Decode(parts[1]));
        Assert.Equal("key", payload.RootElement.GetProperty("iss").GetString());
        Assert.Equal(userId.ToString(), payload.RootElement.GetProperty("sub").GetString());
        var video = payload.RootElement.GetProperty("video");
        Assert.Equal("room-1", video.GetProperty("room").GetString());
        Assert.True(video.GetProperty("roomJoin").GetBoolean());
    }

    [Fact]
    public void Refuses_short_secret()
    {
        var service = new LiveKitTokenService(Options.Create(new LiveKitOptions { ApiSecret = "short" }), TimeProvider.System);
        Assert.Throws<InvalidOperationException>(() => service.CreateJoinToken("r", Guid.NewGuid(), "x"));
    }

    private static string Decode(string part)
    {
        var s = part.Replace('-', '+').Replace('_', '/');
        s += new string('=', (4 - s.Length % 4) % 4);
        return Encoding.UTF8.GetString(Convert.FromBase64String(s));
    }
}

public class RoomOccupancyTests
{
    [Fact]
    public void Entering_a_room_leaves_the_previous_one()
    {
        var occupancy = new InMemoryRoomOccupancy();
        var user = Guid.NewGuid();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();

        occupancy.Enter(a, user);
        var changed = occupancy.Enter(b, user);

        Assert.Equal([a, b], changed);
        Assert.Empty(occupancy.Occupants(a));
        Assert.Equal(b, occupancy.RoomOf(user));
        Assert.Equal(b, occupancy.Leave(user));
        Assert.Null(occupancy.RoomOf(user));
    }
}

public class BrandingRulesTests
{
    [Fact]
    public void Default_look_is_valid() =>
        Assert.Empty(BrandingRules.Validate("Demo Company", "Head office", "#1f2a33", "#26333d", "#e5e9e1"));

    [Fact]
    public void Dark_background_is_rejected_because_text_would_not_read() =>
        Assert.Contains(BrandingRules.Validate("Co", "Office", "#1f2a33", "#000000", "#333333"), e => e.Contains("Background"));

    [Fact]
    public void Walls_must_stand_out_from_the_background() =>
        Assert.Contains(BrandingRules.Validate("Co", "Office", "#1f2a33", "#dfe3dc", "#e5e9e1"), e => e.Contains("Wall"));

    [Fact]
    public void Names_and_hex_colours_are_required()
    {
        var errors = BrandingRules.Validate(" ", new string('x', 81), "blue", "#26333d", "#e5e9e1");
        Assert.Equal(3, errors.Count);
    }

    [Theory]
    [InlineData("#1d4e89", "#ffffff")]
    [InlineData("#f6c453", "#111111")]
    public void Picks_readable_text_on_brand_colour(string brand, string expected) =>
        Assert.Equal(expected, BrandingRules.TextOn(brand));
}

public class GatheringRulesTests
{
    [Theory]
    [InlineData(PresenceStatus.Available, 10)]
    [InlineData(PresenceStatus.Away, 10)]
    [InlineData(PresenceStatus.Focus, null)]
    [InlineData(PresenceStatus.InMeeting, null)]
    public void Only_free_people_join_automatically(PresenceStatus status, int? seconds) =>
        Assert.Equal(seconds, GatheringRules.AutoJoinFor(status));

    [Fact]
    public void Offline_people_are_not_invited() => Assert.False(GatheringRules.CanBeInvited(PresenceStatus.Offline));

    [Fact]
    public void Room_must_fit_everyone_already_inside_plus_organizer_and_invitees()
    {
        var organizer = Guid.NewGuid();
        var inside = new[] { Guid.NewGuid() };
        var invitees = new[] { Guid.NewGuid(), Guid.NewGuid() };
        Assert.True(GatheringRules.Fits(4, inside, organizer, invitees));
        Assert.False(GatheringRules.Fits(3, inside, organizer, invitees));
        // someone already inside who is also invited only counts once
        Assert.True(GatheringRules.Fits(3, [invitees[0]], organizer, invitees));
    }

    [Fact]
    public void Coffee_time_has_a_cooldown_per_person()
    {
        var registry = new RemoteOffice.Realtime.Services.GatheringRegistry();
        var me = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
        Assert.True(registry.TryStartCoffee(me, now));
        Assert.False(registry.TryStartCoffee(me, now.AddMinutes(2)));
        Assert.True(registry.TryStartCoffee(Guid.NewGuid(), now.AddMinutes(2)));
        Assert.True(registry.TryStartCoffee(me, now.AddMinutes(5)));
    }
}

public class ProductNameTests
{
    [Fact]
    public void Webhooks_are_signed_with_the_unifyri_office_header() =>
        Assert.Equal("X-Unifyri-Office-Signature", WebhookSignature.HeaderName);

    [Fact]
    public void Default_token_audience_names_the_product() =>
        Assert.Equal("unifyri-office", new RemoteOffice.Api.Auth.AuthOptions().Audience);
}
