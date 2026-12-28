from pathlib import Path
import hashlib
import re
import sys

# Keep this list aligned with games_sdk/public/blazium/blazium_api_flat.h (sdk-v2.4.11).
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
    "BlaziumAPI_SetConsentForText",
    "BlaziumAPI_SetScene",
    "BlaziumAPI_SetUserDir",
]

# The player library from the sdk-v2.4.11 release of games_sdk. Copy new files from a release after
# checking its SHA256SUMS.txt, and update these hashes and the version in README.md.
LIBRARY = {
    "Plugins/x86_64/blazium_api64.dll": "d44992c4a89700528eef611f847e106bea8652e3c8c47bab598efb230055a30a",
    "Plugins/x86_64/blazium_api64.lib": "52d6157c7b6e6580ededfdf3f8560ccec578bbe2b1ec542fecf93c1e79036d9b",
    "Plugins/x86_64/libblazium_api.so": "caff06eefda62a5999ad05cfa2e381350f6f4fe703094b8b0a095aebe984b472",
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
    # BlaziumBugReports keeps reports for later on every platform, so the calls of the library are not used.
    found = [name for name in found if name not in ("BlaziumAPI_SetConnectionCallback", "BlaziumAPI_SetUserChangedCallback", "BlaziumAPI_SaveBugReport", "BlaziumAPI_SavedBugReports", "BlaziumAPI_ClearSavedBugReports")]
    if found != SYMBOLS:
        print("flat header exports differ from the contract list")
        print("header: " + ", ".join(found))
        sys.exit(1)

jslib = Path("Plugins/WebGL/Blazium.jslib")
if not jslib.is_file():
    print("missing Plugins/WebGL/Blazium.jslib")
    sys.exit(1)
js = jslib.read_text(encoding="utf-8")
for name in ("BlaziumWeb_HasHost", "BlaziumWeb_Call", "BlaziumWeb_Begin", "BlaziumWeb_KnownAuth", "BlaziumWeb_ErrorsRefused", "BlaziumWeb_Token", "godotCall"):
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

# The checkbox of the bug report form names the text of the game exactly when that text is sent.
form = Path("Runtime/UI/BlaziumBugForm.cs").read_text(encoding="utf-8")
for part in (
    "last log lines, and a note from the game)\";",
    "Check(column, extra.Length > 0 ? DetailsNoteText : DetailsText)",
    "if (extra.Length > 0)\n            {\n                text.Append(\"\\n\\n\").Append(extra);",
):
    if part not in form:
        print("the bug report form does not name the text of the game: " + part)
        sys.exit(1)

# The version of the operating system is sent, so both checkbox texts name it.
if form.count("engine, operating system and its version, window size, language, last log lines") != 2:
    print("the bug report form does not name the operating system and its version")
    sys.exit(1)

# The lobby server refuses a type that is not the one set for the game, so an example passes an empty text.
for sample in [Path("README.md"), *Path("Samples~").rglob("*.cs")]:
    if re.search(r'CreateLobby\("[^"]', sample.read_text(encoding="utf-8")):
        print(f"{sample} creates a lobby with a type of its own")
        sys.exit(1)

print("unity contract ok")
