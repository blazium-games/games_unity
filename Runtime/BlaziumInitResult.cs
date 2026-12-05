namespace Blazium.Games
{
    // Same values as EBlaziumAPIInitResult in blazium_api_common.h.
    public enum BlaziumInitResult
    {
        OK = 0,
        FailedGeneric = 1,
        NoHost = 2,
        VersionMismatch = 3,
        NoConfig = 4,
        InvalidConfig = 5,
        NotLoggedOn = 6,
        UnknownGame = 7,
        /// <summary>
        /// The signed-in user does not own this game. Free games also require an install-time license from the Blazium launcher before running.
        /// </summary>
        NotOwned = 8,
    }
}
