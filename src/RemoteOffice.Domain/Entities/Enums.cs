namespace RemoteOffice.Domain.Entities;

public enum PresenceStatus
{
    Offline = 0,
    Available = 1,
    Focus = 2,
    InMeeting = 3,
    Away = 4,
}

public enum RoomType
{
    Private = 0,
    Meeting = 1,
    Lounge = 2,
}

public enum KnockStatus
{
    Pending = 0,
    Accepted = 1,
    Declined = 2,
    Snoozed = 3,
    Expired = 4,
    Cancelled = 5,
}

public enum KnockAnswer
{
    Accept = 0,
    Decline = 1,
    InFiveMinutes = 2,
}

public enum ChannelType
{
    Lounge = 0,
    Room = 1,
    Direct = 2,
}

public enum SlotType
{
    Wall = 0,
    Floor = 1,
    Desk = 2,
    Window = 3,
}

public enum DecorCategory
{
    Plants = 0,
    Library = 1,
    WallArt = 2,
    Furniture = 3,
    WindowView = 4,
    Personal = 5,
}

public enum ConnectorType
{
    None = 0,
    Unifyri = 1,
}
