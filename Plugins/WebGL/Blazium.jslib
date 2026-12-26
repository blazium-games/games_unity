// WebGL bridge. The play page injects window.Blazium. This file only calls that
// object and POSTs to the URL the C# side passes. It does not name a service host.
var LibraryBlaziumWeb = {
    BlaziumWeb_HasHost: function () {
        var host = (typeof window !== "undefined") ? window.Blazium : null;
        return (host && typeof host.godotCall === "function") ? 1 : 0;
    },

    BlaziumWeb_Call: function (methodPtr, paramsPtr) {
        var host = (typeof window !== "undefined") ? window.Blazium : null;
        var method = UTF8ToString(methodPtr);
        var params = UTF8ToString(paramsPtr);
        var text = "";
        var sync = false;
        if (!host || typeof host.godotCall !== "function") {
            text = "{\"ok\":false,\"error\":{\"code\":\"NO_HOST\",\"message\":\"window.Blazium is not available\",\"retryable\":false}}";
            sync = true;
        } else {
            try {
                host.godotCall(method, params, function (json) {
                    sync = true;
                    if (typeof json === "string") {
                        text = json || "";
                    } else {
                        try {
                            text = JSON.stringify(json);
                        } catch (err) {
                            text = "";
                        }
                    }
                });
            } catch (err) {
                sync = true;
                text = "{\"ok\":false,\"error\":{\"code\":\"SERVER_ERROR\",\"message\":\"the host call failed\",\"retryable\":false}}";
            }
        }
        if (!sync) {
            text = "{\"ok\":false,\"error\":{\"code\":\"TIMEOUT\",\"message\":\"the host did not answer\",\"retryable\":true}}";
        }
        var size = lengthBytesUTF8(text) + 1;
        var out = _malloc(size);
        stringToUTF8(text, out, size);
        return out;
    },

    // godotCall answers on a later turn. The callback gets the call's id and the JSON.
    BlaziumWeb_Begin: function (id, methodPtr, paramsPtr, callback) {
        var host = (typeof window !== "undefined") ? window.Blazium : null;
        var method = UTF8ToString(methodPtr);
        var params = UTF8ToString(paramsPtr);
        var answered = false;
        var answer = function (json) {
            if (answered) {
                return;
            }
            answered = true;
            var text = "";
            try {
                text = typeof json === "string" ? json : JSON.stringify(json);
            } catch (err) {
                text = "";
            }
            var jsonPtr = stringToNewUTF8(text || "");
            {{{ makeDynCall("vii", "callback") }}}(id, jsonPtr);
            _free(jsonPtr);
        };
        if (!host || typeof host.godotCall !== "function") {
            answer("{\"ok\":false,\"error\":{\"code\":\"NO_HOST\",\"message\":\"window.Blazium is not available\",\"retryable\":false}}");
            return;
        }
        try {
            host.godotCall(method, params, answer);
        } catch (err) {
            answer("{\"ok\":false,\"error\":{\"code\":\"SERVER_ERROR\",\"message\":\"the host call failed\",\"retryable\":false}}");
        }
    },

    // The auth.getState answer from the init data the page already has. Empty before it arrives.
    BlaziumWeb_KnownAuth: function () {
        var text = "";
        try {
            var init = JSON.parse(window.Blazium.getInitDataJson());
            var player = init.player;
            if (player && typeof player.signed_in === "boolean") {
                var data = { signed_in: player.signed_in, guest: !player.signed_in };
                if (player.signed_in) {
                    if (player.uid) { data.user_id = String(player.uid); }
                    if (player.display_name) { data.display_name = String(player.display_name); }
                    if (player.avatar_url) { data.avatar_url = String(player.avatar_url); }
                    if (player.username) { data.username = String(player.username); }
                }
                if (init.game && init.game.uid) { data.game_uid = String(init.game.uid); }
                text = JSON.stringify({ ok: true, data: data });
            }
        } catch (err) {
            text = "";
        }
        var size = lengthBytesUTF8(text) + 1;
        var out = _malloc(size);
        stringToUTF8(text, out, size);
        return out;
    },

    BlaziumWeb_Token: function (urlPtr, audiencePtr) {
        var url = UTF8ToString(urlPtr);
        var audience = UTF8ToString(audiencePtr);
        var text = "";
        try {
            var xhr = new XMLHttpRequest();
            xhr.open("POST", url, false);
            xhr.setRequestHeader("Content-Type", "application/json");
            xhr.send(JSON.stringify({ audience: audience }));
            if (xhr.status >= 200 && xhr.status < 300) {
                text = xhr.responseText || "";
            } else {
                var body = xhr.responseText || "";
                if (body.indexOf("\"ok\"") !== -1 || body.indexOf("\"code\"") !== -1) {
                    text = body;
                } else {
                    var retry = xhr.status >= 500 ? "true" : "false";
                    text = "{\"ok\":false,\"error\":{\"code\":\"http_" + xhr.status + "\",\"message\":\"the token was refused\",\"retryable\":" + retry + "}}";
                }
            }
        } catch (err) {
            text = "{\"ok\":false,\"error\":{\"code\":\"NETWORK\",\"message\":\"the token request failed\",\"retryable\":true}}";
        }
        if (!text) {
            text = "{\"ok\":false,\"error\":{\"code\":\"NETWORK\",\"message\":\"the token request failed\",\"retryable\":true}}";
        }
        var size = lengthBytesUTF8(text) + 1;
        var out = _malloc(size);
        stringToUTF8(text, out, size);
        return out;
    },

    // Keeps a no to error events, because the page keeps only the choice for usage. 1 saves it, 0 removes it
    // and -1 reads it. Each game on the platform has its own address. Elsewhere the folder tells them apart.
    // Without storage the answer is the value itself, and the no counts until the page is reloaded.
    BlaziumWeb_ErrorsRefused: function (value) {
        try {
            var own = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\./i.test(window.location.hostname);
            var key = "blazium_errors_refused" + (own ? "" : ":" + window.location.pathname.replace(/[^\/]*$/, ""));
            if (value === 1) {
                window.localStorage.setItem(key, "1");
            } else if (value === 0) {
                window.localStorage.removeItem(key);
            }
            return window.localStorage.getItem(key) === "1" ? 1 : 0;
        } catch (err) {
            return value === 1 ? 1 : 0;
        }
    },

    BlaziumWeb_Origin: function () {
        var origin = "";
        try {
            if (typeof window !== "undefined" && window.location && window.location.origin) {
                origin = String(window.location.origin);
            }
        } catch (err) {
            origin = "";
        }
        var size = lengthBytesUTF8(origin) + 1;
        var out = _malloc(size);
        stringToUTF8(origin, out, size);
        return out;
    },

    BlaziumWeb_IsDiscordEmbed: function () {
        try {
            if (typeof window === "undefined" || !window.location) {
                return 0;
            }
            var host = window.location.hostname ? String(window.location.hostname) : "";
            var onDiscord = /\.discordsays\.com$/i.test(host);
            var flagged = false;
            var embed = window.DiscordEmbed;
            if (embed && typeof embed.isDiscordEmbed === "function" && embed.isDiscordEmbed()) {
                flagged = true;
            }
            if (flagged && onDiscord) {
                return 1;
            }
            if (/^\d{17,20}\.discordsays\.com$/i.test(host)) {
                return 1;
            }
        } catch (err) {
        }
        return 0;
    },

    // Forwards godotOnEvent into a C# callback. RunCallbacks drains the queue.
    BlaziumWeb_Listen: function (callback) {
        var host = (typeof window !== "undefined") ? window.Blazium : null;
        if (!host || typeof host.godotOnEvent !== "function" || !callback) {
            return;
        }
        host.godotOnEvent(function (name, json) {
            var namePtr = stringToNewUTF8(name || "");
            var jsonPtr = stringToNewUTF8(json || "{}");
            {{{ makeDynCall("vii", "callback") }}}(namePtr, jsonPtr);
            _free(namePtr);
            _free(jsonPtr);
        });
    }
};

mergeInto(LibraryManager.library, LibraryBlaziumWeb);
