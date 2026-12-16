# Setting up LocalXI on Discord

LocalXI shows "Playing LocalXI" on its players' Discord profiles through Rich Presence. Discord takes the name and
the icon from an application on the Discord Developer Portal, so the team sets that up once:

1. Sign in at https://discord.com/developers/applications with the account that should own LocalXI on Discord, and
   choose **New Application**. Name it **LocalXI** (this is the name people see after "Playing").
2. On **General Information**, upload `localxi-512.png` (in this folder) as the **App Icon**, and copy the
   **Application ID**.
3. On **Rich Presence → Art Assets**, upload the same picture and name it exactly `localxi`. Discord can take a few
   minutes to show new art.
4. Put the Application ID in `ApplicationId` (LocalXI's is 1582887179024334870) in `src/LocalXI.Core/Discord/DiscordPresence.cs` and build. Until it is
   filled in, Rich Presence stays off and the Settings option is greyed out.

The Application ID isn't a secret: every copy of LocalXI includes it, and it only lets LocalXI name itself on
Discord. Rebuild `localxi-discord-icon.png` with `tools/make-mascot-icon.ps1` if the icon changes.

What players see: "In the launcher" or "In Vana'diel" with the time since, and how they play ("Playing solo ·
Classic era, level 75", "Hosting for friends ·", "Playing on a friend's server"). Never an address or a character.
Each player can turn it off in **Settings → Display → Show LocalXI on my Discord profile**.
