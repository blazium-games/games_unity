from pathlib import Path
import hashlib
import re
import sys

# Keep this list aligned with games_sdk/public/blazium/blazium_api_flat.h (sdk-v2.4.3).
SYMBOLS = [
    "BlaziumAPI_InitFlat",
    "BlaziumAPI_Shutdown",
    "BlaziumAPI_RunCallbacks",
    "BlaziumAPI_IBlaziumUser_BLoggedOn",
    "BlaziumAPI_IBlaziumUser_GetUserUid",
    "BlaziumAPI_IBlaziumUser_GetDisplayName",
    "BlaziumAPI_IBlaziumUser_GetAvatarUrl",
    "BlaziumAPI_IBlaziumUser_GetUsername",
    "BlaziumAPI_IBlaziumUser_GetGameUid",
    "BlaziumGameServer_InitFlat",
    "BlaziumGameServer_Shutdown",
    "BlaziumGameServer_RunCallbacks",
    "BlaziumGameServer_LogOn",
    "BlaziumGameServer_LogOff",
    "BlaziumGameServer_BLoggedOn",
    "BlaziumGameServer_GetServerId",
    "BlaziumAPI_CreateLobby",
    "BlaziumAPI_JoinLobby",
    "BlaziumAPI_LobbyStatus",
    "BlaziumAPI_FetchIce",
    "BlaziumAPI_LobbySeat",
    "BlaziumAPI_LeaveLobby",
    "BlaziumAPI_RequestToken",
    "BlaziumAPI_ForgetTokens",
    "BlaziumAPI_StartLogin",
    "BlaziumAPI_LoginState",
    "BlaziumAPI_CancelLogin",
    "BlaziumAPI_Logout",
    "BlaziumAPI_ExportSession",
    "BlaziumAPI_RestoreSession",
    "BlaziumGameServer_VerifyPlayer",
    "BlaziumAPI_SignInWithSteamTicket",
    "BlaziumAPI_GetSteamId",
    "BlaziumAPI_GetSteamExpires",
    "BlaziumAPI_ReportBug",
    "BlaziumAPI_ReportInGameBug",
    "BlaziumAPI_BugNotices",
    "BlaziumAPI_AckBugNotices",
    "BlaziumAPI_Ownership",
    "BlaziumAPI_UnlockAchievement",
    "BlaziumAPI_SetStat",
    "BlaziumAPI_RecordEvent",
    "BlaziumAPI_RecordStandardEvents",
    "BlaziumAPI_Progress",
    "BlaziumAPI_SetPresence",
    "BlaziumAPI_PatchNotices",
    "BlaziumAPI_AckPatchNotices",
    "BlaziumAPI_TransferItem",
    "BlaziumAPI_SocketItem",
    "BlaziumAPI_UnsocketItem",
    "BlaziumAPI_SetItemStats",
    "BlaziumAPI_UseItem",
    "BlaziumGameServer_UnlockAchievement",
    "BlaziumGameServer_SetStat",
    "BlaziumGameServer_RecordEvent",
    "BlaziumAPI_ServerProgressRead",
    "BlaziumAPI_TrackEvent",
    "BlaziumAPI_LevelStart",
    "BlaziumAPI_LevelComplete",
    "BlaziumAPI_LevelFail",
    "BlaziumAPI_CurrencyEarned",
    "BlaziumAPI_CurrencySpent",
    "BlaziumAPI_ItemAcquired",
    "BlaziumAPI_ItemUsed",
    "BlaziumAPI_Purchase",
    "BlaziumAPI_AdEvent",
    "BlaziumAPI_ErrorEvent",
    "BlaziumAPI_Screen",
    "BlaziumAPI_SetGlobalFields",
    "BlaziumAPI_SetPlayerGroup",
    "BlaziumAPI_StartSession",
    "BlaziumAPI_EndSession",
    "BlaziumAPI_SetConsent",
    "BlaziumAPI_FlushEvents",
    "BlaziumAPI_ResetInstallId",
    "BlaziumAPI_DeleteMyData",
    "BlaziumAPI_FetchRemoteConfig",
    "BlaziumAPI_RemoteConfig",
]

# The player library from the sdk-v2.4.3 release of games_sdk. Copy new files from a release after
# checking its SHA256SUMS.txt, and update these hashes and the version in README.md.
LIBRARY = {
    "Plugins/x86_64/blazium_api64.dll": "34524cf7145e62f7aa56bf739b5055ca40045d4a5f6a42e1c733ed2abfe1c382",
    "Plugins/x86_64/blazium_api64.lib": "eb83eb117b7af9e617211f2a164ebb6fc4b91a510fe90b6efc6bffd76dff76e4",
    "Plugins/x86_64/libblazium_api.so": "32a38909a420c301b93f88741b09b6e3c07bb713de6189589258bfaf093277fa",
}
for file, want in LIBRARY.items():
    data = Path(file).read_bytes()
    if hashlib.sha256(data).hexdigest() != want:
        sys.exit(f"{file} is not the recorded library")
    lacks = [name for name in SYMBOLS if name.encode() + b"\0" not in data]
    if lacks:
        sys.exit(f"{file} lacks " + ", ".join(lacks))

root = Path("Runtime")
files = list(root.glob("*.cs"))
if not files:
    print("no Runtime sources")
    sys.exit(1)
text = "\n".join(path.read_text(encoding="utf-8") for path in files)
missing = [name for name in SYMBOLS if name not in text]
if missing:
    print("missing exports: " + ", ".join(missing))
    sys.exit(1)

header = Path("../games_sdk/public/blazium/blazium_api_flat.h")
if header.is_file():
    found = re.findall(r"S_CALLTYPE\s+([A-Za-z0-9_]+)\s*\(", header.read_text(encoding="utf-8"))
    # The callback setters are for hosts that cannot poll; the Unity package polls with RunCallbacks.
    found = [name for name in found if name not in ("BlaziumAPI_SetConnectionCallback", "BlaziumAPI_SetUserChangedCallback")]
    if found != SYMBOLS:
        print("flat header exports differ from the contract list")
        print("header: " + ", ".join(found))
        sys.exit(1)

jslib = Path("Plugins/WebGL/Blazium.jslib")
if not jslib.is_file():
    print("missing Plugins/WebGL/Blazium.jslib")
    sys.exit(1)
js = jslib.read_text(encoding="utf-8")
for name in ("BlaziumWeb_HasHost", "BlaziumWeb_Call", "BlaziumWeb_Begin", "BlaziumWeb_KnownAuth", "BlaziumWeb_Token", "godotCall"):
    if name not in js:
        print("jslib missing " + name)
        sys.exit(1)
for host in (
    "api.blazium.online",
    "sapi.blazium.online",
    "login.blazium.online",
    "lobby.blazium.online",
    "stun.blazium.online",
):
    if host in js:
        print("jslib hardcodes " + host)
        sys.exit(1)

print("unity contract ok")
