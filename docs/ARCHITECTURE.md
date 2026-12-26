# Architecture

## Two playback paths

The player and the extension share a design, with separate implementations. Neither sends audio to the licensing service.

- **Desktop.** [Program.cs](../Videoplayer/Videoplayer.Desktop/Program.cs) registers Windows output and cursor providers. [MainView](../Videoplayer/Videoplayer/Views/MainView.axaml.cs) initializes LibVLC, copies callback PCM into a rented buffer and returns it in a finally block. The processor mutates the buffer before [WASAPI output](../Videoplayer/Videoplayer.Desktop/Audio/WasapiAudioOutput.cs). A UI timer reads the meters. Without an output provider, smart audio controls are disabled.
- **Extension.** The popup requests a capture change from the [service worker](../Videoplayer/DevBrowserExtension/background.js). The [offscreen document](../Videoplayer/DevBrowserExtension/offscreen.js) owns the AudioContext and track. The graph connects the source, input analyser, processor, output analyser and destination in order. When switching tabs, the replacement stream must start before the previous capture is closed. Closing the popup stops its graph updates while capture continues.

## Pro lifecycle

1. The [HTTP service](../Videoplayer/QuietCinema.Licensing/server.mjs) authenticates the webhook and filters the event type and product. For a matching sale, it checks the order identifier and recipient and normalizes the identifier to lowercase.
2. SQLite stores the order ID as a primary key, the key digest and a pending recipient. Duplicate notifications leave the original order in place. HTTP 204 acknowledges processing or an ignored event. It does not confirm delivery.
3. A single worker fetches up to 20 due orders. The mail adapter receives the same derived key on a retry while the signing secret stays stable. Success clears the recipient. Failure schedules a retry after one minute. A crash after SMTP acceptance and before the database update can cause a duplicate message.
4. The extension sends the entered key to the validation endpoint. Active status is cached with the API URL and confirmation time in browser-local storage. The popup requests revalidation after 24 hours. An explicit denial clears the cache. Temporary network failure leaves the prior confirmation subject to the seven-day limit.
5. The operator revokes an order through the private administrative CLI. A revoked order remains in the table so a duplicate sale notification cannot re-enable it. Cached clients can lag behind the server.

## Operational constraints

Run one service instance on persistent storage. The worker lock is process-local. There is no distributed queue. The service filters on product and event, with no price or currency comparison. Confirm that this matches the payment contract before enabling live orders. See [security](SECURITY.md) for private data and [verification](BUILDING.md) for offline tests.
