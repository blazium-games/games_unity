# Blazium Games for Unity

Unity package for [Blazium Games](https://blazium.games), a game publishing platform operated by Divine Games, Inc. The package name is `com.blazium.games`. It covers init, callbacks, the logged-on user, lobbies, a Steam ticket, bug reports, ownership, achievements, stats, events, presence, patch notices, items, and the dedicated server.

## Install

Download `com.blazium.games-<version>.tgz` from [Releases](https://github.com/blazium-games/games_unity/releases) and use Package Manager (**Add package from tarball**). The package includes `blazium_api64.dll`, `blazium_api64.lib`, and `libblazium_api.so` from the [sdk-v2.4.11](https://github.com/blazium-games/games_sdk/releases/tag/sdk-v2.4.11) redistributables, under `Plugins/x86_64`. The libraries have their own terms, the [SDK agreement](https://github.com/blazium-games/games_sdk/blob/main/SDK_AGREEMENT.txt). Put `game.blaze` beside the built player. Add one `BlaziumTick`. Do not also call `RunCallbacks` every frame, and do not call `BlaziumApi.Init` and `BlaziumGameServer.Init` in the same process. macOS has no player library. On Linux the library supports x86-64 systems with glibc 2.28 and the libstdc++ of GCC 8, or newer. Debian 10, Ubuntu 20.04 and RHEL 8 are the oldest that have both.

The public `ReportBug` method sends the in-game report. An empty build id and an empty screenshot path omit those parts. A screenshot must be a PNG, JPEG or WebP of up to 32 MiB, or 2 MiB in the browser, where it is sent to the play page. If it cannot be read or sent, the report goes without it and the returned JSON has `screenshot_missing` with the reason. The launcher also checks that the path belongs to the game. From the log text that you pass, the package removes the names of the user and the computer, the user's home folder, and the values of start options such as `--password` before it sends or stores it. Only whole words are removed. A name of two letters is removed only in the same capitals, and a name of one letter stays. So do `root`, `user` and `localhost`. Leave other personal data out of the text yourself.

The long guide is [Engines](https://docs.blazium.games/docs/engines).

## Bug report form

Put **Blazium > Bug Report Form** on one object of the first scene, enter the game uid and the id of this build, and open it from your menu:

```csharp
bugForm.Open("last checkpoint: bridge");
```

The form takes a picture of the game before it opens, and shows it. The picture and the technical details (scene, time, engine, operating system and its version, window size, language, last log lines and your text) are only sent when the player ticks them. Nothing is sent before the player presses Send. It works with mouse, touch, keyboard and gamepad, and with the old and the new input system. Of the log, only lines from the first scene on are sent, at most 64 KiB. The package marks that place with one line in the log, because Unity writes folders of the player and the graphics card above it. In the lines after it the form removes the names of the computer and the user, home folders, IDs, network and email addresses, the options of web addresses, and what looks like a token or a password, also after a start option such as `--password`. It cannot know every format, so do not log passwords or personal data. The game time stands still while it is open. Colors, font and texts are fields of the component, and `Translate` can translate each text. When you give a text to `Open`, the checkbox shows `DetailsNoteText`, which also names the note from the game. The form needs the packages Unity UI, Screen Capture and Image Conversion. Without them the rest of this package still works.

For a form of your own, use the same sender:

```csharp
BlaziumBugReports.Configure(gameUid, buildId, session);   // session only for BlaziumPlayerSession
var result = new BlaziumBugResult();
yield return BlaziumBugReports.Send(new BlaziumBugReport { Message = text, ClientVersion = Application.version }, result);
```

- `Sent` means the service stored it. `Failed` means it did not, and `Error` says why. Send the same text again to try once more: it is the same report and can never become two tickets.
- `Saved` means there was no connection. The report waits in the game's data folder and is sent at the next start, after a sign-in or after a report that went through. At most five reports wait, for seven days, with a picture of up to 2 MiB. A player's report is only sent for that player. `BlaziumTick` or the form does this, and `ClearSaved()` deletes them.
- An account that may not send reports sees the reason. Its report is not kept and not sent as a guest's.
- Nothing is kept in a browser, or when the player signed in through the Blazium launcher. There a second try can become a second ticket if the first one did arrive, unless the launcher is new enough to know the id of a report.
- If the player agreed to usage events and a play session runs, the report names that session. Without that yes, and in a report that was saved for later, there is no session.

## Scripted API

`BlaziumApi.RequestToken("sapi")` asks the host for a short-lived token for this game only. The package never mints a token and never sees the login token. `BlaziumSapi` calls `https://sapi.blazium.online/v1/{game_uid}/{logic}` with that token, retries a 429 or 503 with the same `Idempotency-Key`, and asks for a fresh token once after a 401. A 503 that our host turned into a 504 is retried too. Any other 504 is not, because the script may already have changed something. Run it from a coroutine:

```csharp
var sapi = BlaziumUnitySapi.Create();
var result = new BlaziumSapiResult();
yield return sapi.Call("score_submit", "POST", "{\"score\":10}", result);
if (!result.Success) Debug.Log(result.ErrorKey + ": " + result.Message);
```

Pass `anonymous: true` for logic marked `auth = anonymous`. A WebGL build asks the play origin's `POST /blazium/token` instead of a host. The audience `lobby` is also available from `RequestToken`. Tokens expire in minutes and are refused for everything else, so never store one. This needs `blazium_api64.dll` / `libblazium_api.so` from SDK 2.1.0 or newer, such as the bundled one; an older library returns `sdk_too_old`.

## Events

```csharp
BlaziumUser.RecordEvent("level_complete", "{\"score\":1200}");
```

Register the event name for the game first. The second argument is optional: a JSON object of at most 4 KiB. On desktop, fields need the library of SDK 2.4.0 or newer. An older one returns `NOT_SUPPORTED` and nothing is sent.

`RecordStandardEvents(buildId)` records `session_start`. In a WebGL build it is sent without a player or device id, `buildId` must be the build the page is running, and a repeated call in one run counts once. On desktop, leave `deviceUid` empty: the library of SDK 2.4.0 makes its own random install id after the player agreed. With an older library all players then share one id.

### Test mode

Test mode is on in the Unity editor. An event is sent at once, marked as a test so it never counts as a player, and the Console shows what the service said:

```csharp
BlaziumTestMode.GameUid = "<game_uid>";
BlaziumTestMode.BuildId = "<build_id>";     // any registered build of the game
BlaziumUser.RecordEvent("level_complete", "{\"scroe\":1200}");
// [Blazium test] level_complete: accepted, but level_complete has no field scroe. Did you mean score?
```

No launcher, sign-in or library is needed. While the two ids are missing, events go the normal way and the Console says so once. `BlaziumTestMode.Enabled = false` turns it off. Set `BlaziumTestMode.Log` to receive the lines yourself. Players' builds never use it unless you set `Enabled`.

In a WebGL build these two calls return `TIMEOUT`, because the page answers later. See below. Do not send an event again because of that.

### Analytics and consent

```csharp
BlaziumAnalytics.SetConsent(crashes: true, errors: true, performance: true, usage: true);
BlaziumAnalytics.LevelComplete("w1-3", "{\"score\":120}");
```

`BlaziumAnalytics` has typed calls for levels, currencies, items, purchases, ads, errors and screens. On desktop it needs the library of SDK 2.4.0 or newer; an older one returns `NOT_SUPPORTED`.

With that library, set `"require_consent": true` in `game.blaze` (an older library refuses the file with this key), so that nothing is stored or sent before the player chose. Without it, events are sent until the player refuses. A refusal deletes the events that were not sent yet.

#### Sessions

Put **Blazium > Analytics Session** on one object of the first scene and enter the game uid and the id of this build. It starts the session, sends what waits when the player leaves the app, starts a new session after 30 minutes away, and ends the session on quit. In a browser the page does this. The **Analytics** sample asks the player once and sends a level.

#### Play sessions

With the player's yes, the service keeps a record of each run: its scene, its length and how it ended. The player has to read these words before that yes, so show them in your own window:

```csharp
// question.text = BlaziumAnalytics.PlaySessionWords;
BlaziumAnalytics.SetConsentForText("{\"usage\":true,\"errors\":true}", BlaziumAnalytics.PlaySessionText);
```

- `SetConsent` works as before and is never a yes to play sessions. Called again with the same yes, for example at each start, it keeps the words that the player read. A no always counts.
- A new yes ends the running session and starts another, so nothing from before the yes becomes part of a play session.
- Once a minute the package sends a sign of life with the name of the scene, and the number of errors if the player accepts errors. It is not stored on the device. On a phone it stops while the app is in the background.
- The words are also in the [docs](https://docs.blazium.games/docs/analytics/consent). If your game has no Blazium sign-in, you can leave out the last sentence.
- Windows and Linux need the library of SDK 2.4.11 or newer, which is included. With an older one the Console says so once, and events work as before. In a browser the call makes play sessions only on a Blazium game page that allows them. Anywhere else a yes counts like `SetConsent`.

#### Android, iOS, tvOS and macOS

There is no Blazium library for these platforms. From 2.6.0 the package sends the events itself:

- It needs the game uid and the build id, from **Analytics Session** or `BlaziumAnalytics.Configure(gameUid, buildId)`. Until then each call answers `NOT_CONFIGURED`.
- Nothing is stored or sent before `BlaziumAnalytics.SetConsent`. Turn **Require Consent** off only when you do not have to ask.
- Events wait in `Application.persistentDataPath`, at most 5 MiB and 7 days, and go again after a failed request. Keep an Analytics Session or a `BlaziumTick` in the scene, or nothing is sent on time.
- An event names the app version, platform, processor type, system version, Unity version and language. It has a random id of this installation, and no serial number or advertising id.
- `BlaziumAnalytics.DeleteMyData()` deletes everything on the device at once and asks the service to delete its part, again at the next start when it cannot be reached.

Sign-in, lobbies, bug reports and `BlaziumUser.RecordEvent` still need the library or `BlaziumUnitySignIn`.

#### Remote config and A/B tests

Settings that you publish on the **Remote config** page of the game reach the players without a new build:

```csharp
BlaziumRemoteConfig.Updated += ApplySettings;   // the values changed
BlaziumRemoteConfig.Fetch();                    // once, after Init or BlaziumAnalytics.Configure
double gold = BlaziumRemoteConfig.GetNumber("start_gold", 100);
```

- `GetString`, `GetNumber`, `GetBool` and `GetJson` return your fallback until there is an answer, or when the value has another type. No call waits for the network.
- The values are asked for again every five minutes. The last answer is kept on the device for a start without network.
- It works without analytics consent. A player who accepted `usage` can also be in an A/B test, and each event then names the test and the version by itself. After a refusal the player gets the normal values.
- A setting or a test can also be meant for a group of players that you saved. A player gets the value of the group when they are signed in, accepted `usage` and confirmed to Blazium that they are 18 or older. Student accounts always get the normal values. The package asks for it by itself, with a short-lived token of the player. The values of a group are never saved on the device, and they end after a sign-out or a refusal. On Windows and Linux this needs the library of SDK 2.4.10 or newer, which is included, and an up-to-date launcher if the player signs in through it. With older ones the player gets the normal values.
- Windows and Linux need the library that came with this version of the package. With an older one the call returns `NOT_SUPPORTED` and each value is your fallback.
- On Windows and Linux the launcher tells the library which build runs. If your game also starts without the launcher, put `"build_id"` into `game.blaze` or call `BlaziumUser.RecordStandardEvents(buildId)` first. Without a build id `Fetch` returns `missing_build`.
- Keep an Analytics Session or a `BlaziumTick` in the scene, or nothing is updated.

#### Exceptions

`BlaziumErrors` reports C# exceptions that nothing in your game caught. They appear on the **Errors** page of the game, with type, text and stack. It is off until you turn it on:

```csharp
BlaziumAnalytics.Configure("<game_uid>", "<build_id>");
BlaziumErrors.Enable();
BlaziumAnalytics.SetConsent(crashes: false, errors: true, performance: false, usage: false);   // after you asked the player
```

- Nothing is kept or sent before the player accepts `errors`, so an exception before that is not reported. A refusal deletes what waits. On Windows and Linux call `SetConsent` at each start, because the package cannot read the choice that the library saved.
- A report has no id of the player or device. A file outside your project is left out, but an exception's text goes along, so do not put personal data in it.
- The same exception is counted and sent at most every 30 seconds, with up to 50 different ones at a time. What was not sent when the game closes is lost.
- File and line are only there in builds that have them, such as development builds. Other builds send the names of the functions.
- Keep an Analytics Session or a `BlaziumTick` in the scene, or nothing is sent.
- It works on Windows, Linux, macOS, Android, iOS and tvOS. It does not work in the editor or in a browser game, and it does not catch native crashes.

#### Custom metrics

`BlaziumMetrics` measures numbers of your own, such as shots fired or a loading time, and compares them between builds on the **Metrics** page. It is off until you turn it on:

```csharp
BlaziumAnalytics.Configure("<game_uid>", "<build_id>");
BlaziumMetrics.Enable();
BlaziumAnalytics.SetConsent(crashes: false, errors: false, performance: true, usage: true);   // after you asked the player
BlaziumMetrics.SetAttributes("{\"difficulty\":\"hard\"}");

BlaziumMetrics.Count("shots_fired", 1, "count", "{\"weapon\":\"bow\"}");
BlaziumMetrics.Gauge("enemies_alive", 12);
BlaziumMetrics.Distribution("level_load_time", 840, "ms");
```

- `Count` adds up, `Gauge` is a level that goes up and down, and `Distribution` gives you percentiles. A metric keeps the kind and the unit it was first sent with.
- Attributes are text, numbers, `true` or `false`, up to 8 for each metric. Use a few fixed values, and never a name, an email or an account ID.
- Values are added up on the device and sent every 5 minutes, and when the player leaves the app. What could not be sent waits in `Application.persistentDataPath` for up to 7 days. `BlaziumMetrics.Flush()` sends at once.
- Nothing is kept or sent before the player accepts `performance`. A refusal deletes what waits. On Windows and Linux call `SetConsent` at each start, because the package cannot read the choice that the library saved.
- A call returns `false` when the value is not counted. The Console says why, once for each reason.
- To count devices, the random id of the installation goes along on Android, iOS, tvOS and macOS when the player accepts `usage`. On Windows and Linux the number of devices stays 0, so the comparison of two builds answers `not_enough_data` when only those systems send.
- Keep an Analytics Session or a `BlaziumTick` in the scene, or nothing is sent.
- It works in the editor, where values are marked as editor runs. It does not work in a browser game.

In a WebGL build the page has one choice, `usage`, and one player group. A refusal of error events is kept in the browser. Call `SetConsent` at each start anyway: a browser can block storage, and then the refusal counts only until the page is reloaded.

## Answers in a WebGL build

The page answers a call after it has returned. Such a call returns the code `TIMEOUT`, and the answer comes to `BlaziumWebHost.HostReply`, raised from `BlaziumApi.RunCallbacks` (`BlaziumTick` calls that each frame):

```csharp
BlaziumWebHost.HostReply += (method, json) => Debug.Log(method + " " + json);   // player.event {"ok":true,...}
```

- `Init` returns `OK` when the page is there.
- `IsLoggedOn`, `UserUid`, `LoginState` and the other user calls give the last state the page sent. Right after `Init` the page may not know yet: `IsLoggedOn` is false and `LoginState` returns `TIMEOUT`. Ask again on a later frame.
- Coroutines such as `BlaziumSapi.Call`, `session.Restore` and `session.Logout` wait for the answer, for at most 60 seconds. Those answers do not go to `HostReply`.
- `RequestToken` still returns its answer directly.

## Player sign-in without the launcher (2.2.0)

`BlaziumPlayerSession` signs a player in from any Unity platform with C# only: no `blazium_api64.dll`, no launcher, no `game.blaze`. It shows a link, a QR code, or a short code, waits for the player to finish on blazium.games, renews the session, and returns scoped tokens for `sapi`, `lobby` and `server`, plus chat access for the Blazium IRC server. A dedicated server accepts a `server` token once, so `Get("server", reply)` returns a new one each time: ask right before the player joins, at most 30 times a minute. A returning player is restored from the store.

A saved session counts as signed in only after the Blazium service accepts it, so `Restore()` needs the network; offline, the player stays signed out and `Error` says why. A session your game kept somewhere else is restored with `yield return session.Restore(savedSession)`. `Use(savedSession)` cannot wait for the service, so it no longer signs anyone in.

```csharp
var session = BlaziumUnitySignIn.Create("<game_uid>");
yield return session.Restore();
if (!session.LoggedOn) yield return session.SignIn();      // show session.LoginUrl / UserCode while State == Waiting
var sapi = BlaziumUnitySignIn.CreateSapi(session);          // BlaziumSapi that uses the session
```

In a WebGL build `SignIn` opens the page's own sign-in, so there is no link or code to show. The state stays `Waiting` until the player is done, for at most 31 minutes. The page does not say when the player closes its sign-in, so offer a button that calls `session.Cancel()`.

The session is never written to `PlayerPrefs` as plain text (`PlayerPrefs` is **not encrypted**). The default store seals it with Windows DPAPI on Windows and keeps it in memory only on other platforms, so the player signs in again on the next run. On a phone or console pass `new BlaziumPlayerPrefsStore(gameUid, protector)` with an `IBlaziumSecretProtector` over the Keystore or the Keychain, or implement `IBlaziumSessionStore` over protected save data. A plain-text session left by 2.2.0 is erased the first time the store is used. The `Player sign-in` sample (Package Manager, Samples) shows the full flow. The runtime is netstandard2.0; the logic is covered by `tests/SapiTests` (run with `dotnet run`), the Unity-only parts compile only inside Unity and were not run in an editor here. When a native library is present `BlaziumSapi` still prefers it, so a game that runs both in and out of the launcher needs no change.

### Launches that count for the store

The [launch health](https://docs.blazium.games/docs/crash-reporting#launches-that-count-for-the-store) on a store page counts signed-in players only. Record the launch once per run, when your first screen is up:

```csharp
var result = new BlaziumSapiResult();
yield return session.RecordLaunch("<build_id>", installId, (int)(Time.realtimeSinceStartup * 1000), playerAgreed, result);
```

- `playerAgreed` is the player's own yes to analytics. Nothing is sent when it is `false` or when nobody is signed in.
- `installId` is a random id that you keep on the device, such as `Guid.NewGuid().ToString("N")` saved in `PlayerPrefs`. Delete it when the player withdraws the yes.
- The launch counts when `result.Body` says `"verified":true`. The player must hold the game, have a confirmed account and not work on it.
- In the editor with test mode on, it is sent as a test and never counts. A WebGL build answers `NOT_SUPPORTED`.

## Platform

- Docs: [docs.blazium.games](https://docs.blazium.games) and the map [llms.txt](https://docs.blazium.games/llms.txt)
- Support: [blazium-games/support](https://github.com/blazium-games/support/issues). Status: [status.blazium.games](https://status.blazium.games)

## This repo

A push to `master` publishes the UPM tarball. A `templates-*` tag is the engine host, not this library. This package does not proxy a Discord activity.

## License

Licensed under the MIT License — see [LICENSE](LICENSE).

### Lobby chat in browser games

If your game sends chat through the page SDK, subscribe to `BlaziumWebHost.LobbyChatRejected` and unsubscribe when leaving the screen. The callback receives JSON with `request_id`, `code` and `message` on the next callback tick. A successful send only means the message went to the socket. A later `CHAT_REJECTED` leaves the player in the lobby. The page SDK must support `lobby.chat_rejected`. Existing `HostEvent` listeners still receive events, including the raw `lobby.message`. Handle the refusal once. The native lobby wrapper has no chat send method.
