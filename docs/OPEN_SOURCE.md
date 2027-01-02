# Open-source projects that can help

Researched December 2026. Check each licence before copying code. AGPL projects are fine to learn from or run as a separate service, but their code can't be pasted into a closed-source commercial product without publishing yours.

## Already used

| Project | Licence | Used for |
| --- | --- | --- |
| [LiveKit server](https://github.com/livekit/livekit) | Apache-2.0 | Audio, video and screen share (self-hosted SFU) |
| [LiveKit Components](https://github.com/livekit/components-js) | Apache-2.0 | Call UI in React (`VideoConference`) |
| [web-push-csharp](https://github.com/web-push-libs/web-push-csharp) (`WebPush` NuGet) | MPL-2.0 | Sending knock and invite notifications to browsers (Web Push with VAPID); used unchanged as a library |
| [ASP.NET Core SignalR](https://github.com/dotnet/aspnetcore) | MIT | Live presence, knocks and chat |
| [coturn](https://github.com/coturn/coturn) | BSD-3 | TURN relay for strict firewalls (optional compose profile) |

## Worth reusing or studying

| Project | Licence | What to take from it |
| --- | --- | --- |
| [LiveKit Meet](https://github.com/livekit-examples/meet) | Apache-2.0 | Full call screen: device settings, screen share layout, chat during calls. Copy its patterns to improve `CallPanel`. |
| [livekit/hq](https://github.com/mheers/hq) (fork of LiveKit's sample) | see repo | A virtual office sample on LiveKit. Useful for spatial audio and data-channel ideas. |
| [SkyOffice](https://github.com/kevinshen56714/SkyOffice) | MIT | Gather-style office (Phaser + Colyseus). Ideas for a walkable map later. Its pixel art is by LimeZu and is licensed separately. |
| [Meetropolis](https://github.com/lass-machen/meetropolis) | AGPL-3.0 / MIT parts | Self-hosted office with LiveKit + Colyseus + Prisma. Good reference for deployment and spatial audio. Learn from it; don't copy AGPL code. |
| [WorkAdventure](https://github.com/workadventure/workadventure) | AGPL-3.0 (with Commons Clause per some listings) | The best-known open-source virtual office. Study its map editor and "bubble" conversations. Don't copy code. |
| [Huly](https://github.com/hcengineering/platform) | EPL-2.0 | Project management with a built-in virtual office on LiveKit, the closest thing to Unifyri + Unifyri Office. Worth studying as a competitor and for its office/tracker integration. |
| [Keycloak](https://github.com/keycloak/keycloak) | Apache-2.0 | Shared login for Unifyri and the office (`Auth:Authority`). |
| [OpenIddict](https://github.com/openiddict/openiddict-core) | Apache-2.0 | Alternative to Keycloak if you'd rather host OIDC inside a .NET app. |
| [Excalidraw](https://github.com/excalidraw/excalidraw) / [tldraw](https://github.com/tldraw/tldraw) | MIT / tldraw licence | A whiteboard for meeting rooms. Excalidraw's MIT licence is the simpler choice for a commercial product. |
| [Kenney asset packs](https://kenney.nl/assets/furniture-kit) | CC0 | Free furniture and interior sprites to extend the decoration catalog beyond the hand-drawn SVGs. |
| [ImageSharp](https://github.com/SixLabors/ImageSharp) | Six Labors Split License | Resizing uploads to 1024 px + 256 px thumbnails. Free under the company size limit; check the licence. |
| [Unleash](https://github.com/Unleash/unleash) | Apache-2.0 | Feature flags per tenant (e.g. turn decoration or uploads on per customer). |

## Product notes from the research

- Gather's comparison page lists "personalize desk" as a feature, so customisable personal spaces are an expected part of the category.
- Roam's comparison shows integrations shown on the map (GitHub PRs, Figma comments) and "out of office, back at" status are selling points. Door badges from Unifyri tasks fit this pattern.
- Several open-source offices limit free self-hosted use, such as Meetropolis's 25 concurrent users. Clear pricing for the standalone plan versus the Unifyri add-on can stand out.
