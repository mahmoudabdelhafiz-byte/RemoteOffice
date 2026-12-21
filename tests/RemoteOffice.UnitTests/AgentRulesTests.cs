using RemoteOffice.Domain.Entities;
using RemoteOffice.Domain.Rules;

namespace RemoteOffice.UnitTests;

public class AgentRulesTests
{
    [Theory]
    [InlineData("working", PresenceStatus.Available)]
    [InlineData("idle", PresenceStatus.Available)]
    [InlineData("waiting_for_you", PresenceStatus.Available)]
    [InlineData("off", PresenceStatus.Away)]
    [InlineData("something new", PresenceStatus.Away)]
    public void Agent_state_sets_the_door(string state, PresenceStatus expected) =>
        Assert.Equal(expected, AgentRules.PresenceFor(state));

    [Theory]
    [InlineData("https://reachfits.example", true)]
    [InlineData("https://marketingiq.barmageyat.net/", true)]
    [InlineData("http://localhost:8765", true)]
    [InlineData("http://127.0.0.1:8765", true)]
    [InlineData("http://reachfits.example", false)]
    [InlineData("ftp://reachfits.example", false)]
    [InlineData("not a url", false)]
    [InlineData("", false)]
    public void Agent_address_must_be_https_except_on_this_machine(string url, bool ok) =>
        Assert.Equal(ok, AgentRules.IsValidBaseUrl(url));

    [Fact]
    public void New_office_goes_in_the_first_free_cell()
    {
        // The demo floor: four offices in row 0, two offices + meeting room A in row 1, meeting room B + lounge in row 2.
        var rooms = new List<(int X, int Y, int W, int H)>
        {
            (0, 0, 1, 1), (1, 0, 1, 1), (2, 0, 1, 1), (3, 0, 1, 1),
            (0, 1, 1, 1), (1, 1, 1, 1), (2, 1, 2, 1),
            (0, 2, 2, 1), (2, 2, 2, 1),
        };
        Assert.Equal((0, 3), FloorPlanRules.FirstFreeCell(rooms, 4));
        Assert.Equal((1, 0), FloorPlanRules.FirstFreeCell([(0, 0, 1, 1), (2, 0, 1, 1)], 4));
        Assert.Equal((0, 0), FloorPlanRules.FirstFreeCell([], 4));
    }
}
