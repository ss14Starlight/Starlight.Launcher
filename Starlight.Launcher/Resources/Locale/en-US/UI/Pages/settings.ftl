# Categories

settings-menu-general-category = General
settings-menu-game-category = Game
settings-menu-logs-category = Logs
settings-menu-updates-category = Updates
settings-menu-servers-category = Servers
settings-menu-appearance-category = Appearance
settings-menu-server-list-category = Server List
settings-menu-tray-category = Tray
settings-menu-development-category = Development
settings-menu-discord-rpc-category = Rich Presence
settings-menu-ignored-category = Ignored

# General

settings-menu-reset-option = Reset Settings
settings-menu-reset-confirm-title = Reset Settings to Defaults
settings-menu-reset-confirm-text = Are you sure you want to reset the settings to their defaults?
settings-menu-reset-confirm-yes = Yes
settings-menu-reset-confirm-cancel = Cancel

settings-menu-language-option = Language
settings-menu-language-option-description = Select the language for the app.
settings-menu-language-option-system = System

settings-menu-multiple-clients-option = Prevent Multiple Clients
settings-menu-multiple-clients-option-description = Prevents launch of multiple clients at once.
settings-menu-claim-game-links-option = Open ss14:// links here
settings-menu-claim-game-links-option-description = Server links open in this launcher, even if the official one is installed: they are taken over on every start. When off, they are given back to the previous launcher.
settings-menu-ready-to-run-option = Faster game startup
settings-menu-ready-to-run-option-description = Use precompiled .NET code when launching the game. When off, all code is compiled from scratch on every launch, which makes startup slower. Applies from the next launch.

settings-menu-prereleases-option = Pre-release Updates
settings-menu-prereleases-option-description = Offer test versions of the launcher. They may be unstable.

settings-menu-data-folder-option = Data Folder
settings-menu-data-folder-option-description = Select folder which will be used to store data.
settings-menu-data-folder-no-access-title = No access to the folder
settings-menu-data-folder-no-access-text = The launcher can't write to "{ $path }". This folder probably requires administrator rights, so downloading and updating game files will fail. Choose another folder.

settings-menu-logs-folder-option = Logs Folder
settings-menu-logs-folder-option-description = Select folder which will be used to store logs.

settings-menu-logs-split-mode-option = Logs Split Mode
settings-menu-logs-split-mode-option-description = Determines how logs are split into separate files.

settings-menu-logs-combine-streams-option = Combine Logs Streams
settings-menu-logs-combine-streams-option-description = Combines stdout and stderr streams into a single log file.

settings-menu-log-retain-amount-option = Log Retention Amount
settings-menu-log-retain-amount-option-description = Determines how many log files to keep.

settings-menu-log-max-size-option = Log Size Limit (MB)
settings-menu-log-max-size-option-description = How much disk space client logs may take in total. When exceeded, the oldest entries are deleted. 0 means no limit.

settings-menu-update-option = Check for update
settings-menu-update-latest = You are already on the latest version.
settings-menu-update-found = version { $latest } is now available!
settings-menu-update-download = Download

# Servers

settings-menu-hub-list-option = Hub List
settings-menu-hub-list-option-description = Manage the list of hubs.
settings-menu-hub-list-option-add-tooltip = Add hub
settings-menu-hub-list-option-empty-values = No hubs configured. Click + to add one.
settings-menu-hub-list-option-text-label = Hub URL

settings-menu-auth-list-option = Auth Servers List
settings-menu-auth-list-option-description = Manage the list of auth and select current auth server.
settings-menu-auth-list-option-add-tooltip = Add auth server
settings-menu-auth-list-option-empty-values = No auth servers configurated. Click + to add one.
settings-menu-auth-list-option-text-label = Auth Server URL
settings-menu-auth-selected = Current authorization server

settings-menu-deauth-onchange-option = Deauth On Change
settings-menu-deauth-onchange-option-description = Should we deauth launcher after changing auth server?

settings-cdns-option = Cdns
settings-cdns-option-description = Manage the list of cdn servers used for downloading client engine.
settings-cdns-option-add = Add CDN
settings-cdns-option-empty = No CDNs configured. Click + to add one.
settings-cdns-option-name-label = CDN Name
settings-cdns-option-important-tooltip = Important
settings-cdns-option-enabled-tooltip = Enabled
settings-cdns-option-key-label = CDN Public Key
settings-cdns-option-mirrors-label = CDN Mirrors
settings-cdns-option-add-mirror = Add CDN Mirror
settings-cdns-option-important-warning-title = Important Change Warning
settings-cdns-option-important-warning-body = 
    You are about to change a CDN server marked as important. 
    This action will break some futures of application.
    Please ensure that you know what you're doing.
settings-cdns-option-important-warning-hint = 
    This will break discord auth.
    Proceed with caution.
settings-cdns-option-important-warning-cancel = Cancel
settings-cdns-option-important-warning-confirm = Confirm
settings-cdns-option-key-unlock-tooltip = Unlock public key editing
settings-cdns-option-key-lock-tooltip = Lock public key editing
settings-cdns-option-key-unlock-warning-title = Edit CDN public keys?
settings-cdns-option-key-unlock-warning = Public keys decide which engine builds the launcher trusts. Only add keys you got from the CDN owner directly: a wrong key breaks engine downloads, and a key from someone you don't trust lets them run their own code on your computer. Changing the key of the Starlight CDN breaks Discord and Steam login.

# Appearance

settings-menu-theme-option = Theme
settings-menu-theme-option-description = Select the theme for the app.

settings-menu-navigation-bar-option = Navigation Position
settings-menu-navigation-bar-option-description = Select the position of the navigation bar.

settings-menu-animated-background-option = Animated background
settings-menu-animated-background-option-description = Drifting stars in the background and camera flights between pages. Turning it off saves CPU while the launcher is open.
settings-menu-holiday-themes-option = Holiday themes
settings-menu-holiday-themes-option-description = Switch to a themed look during holidays and days of remembrance. Turning it off keeps your chosen theme all year.

settings-menu-bottom-search-option = Bottom Search
settings-menu-bottom-search-option-description = Place search bar at the bottom of the toolbar(when tags bar and search bar together).

settings-menu-bottom-search-bar-option = Bottom Search Bar
settings-menu-bottom-search-bar-option-description = Place search bar at the bottom of the server list.

settings-menu-bottom-tags-bar-option = Bottom Tags Bar
settings-menu-bottom-tags-bar-option-description = Place tags bar at the bottom of the server list.

settings-menu-tags-bar-open-option = Tags Bar Open
settings-menu-tags-bar-open-option-description = Should we keep tags bar open by default?
settings-menu-round-info-collapsed-option = Round Info In Row
settings-menu-round-info-collapsed-option-description = Show the map, game mode and round id in the server row without expanding it.

# Tray

settings-menu-tray-collapse-start-option = Collapse on Start
settings-menu-tray-collapse-start-option-description = Start the app minimized to the system tray.

settings-menu-tray-collapse-run-option = Collapse on Run
settings-menu-tray-collapse-run-option-description = Minimize the app to the system tray when running game.

settings-menu-tray-uncollapse-end-option = Uncollapse on End
settings-menu-tray-uncollapse-end-option-description = Expand the app from system tray when closing game.

settings-menu-tray-collapse-close-option = Collapse on Close
settings-menu-tray-collapse-close-option-description = Minimize the app to the system tray when closing it.

settings-menu-tray-collapse-minimize-option = Collapse on Minimize
settings-menu-tray-collapse-minimize-option-description = Minimize the app to the system tray when minimizing it.

# Discord RPC

settings-menu-discord-presence-option = Discord Presence
settings-menu-discord-presence-option-description = Show status in your Discord.

settings-menu-discord-presence-buttons-option = Show presence buttons
settings-menu-discord-presence-buttons-option-description = Should we show "Download" and other "ad" buttons in Discord Rich Presence?

settings-menu-discord-presence-states-option = Presence States
settings-menu-discord-presence-states-option-description = You can manage different states and it's priority to change your Discord Presence.

# Development(Advanced)

settings-menu-development-gles-option = Compatability Mode (GLES2)
settings-menu-development-gles-option-description = Enable compatibility mode for devices with older graphics hardware. This may reduce performance on modern systems.

settings-menu-development-signing-option = Disable Engine Signature Verification
settings-menu-development-signing-option-description = Disable signature verification for engine files. This is intended for development purposes and may pose security risks if enabled in production environments.(Works only with Debug configuration)

settings-menu-development-engine-override-option = Engine Override
settings-menu-development-engine-override-option-description = Override the default engine executable path. This is intended for development purposes and may cause issues if set incorrectly.

settings-menu-development-engine-override-path-option = Engine Override Path
settings-menu-development-engine-override-path-option-description = The file path to the engine executable to use when Engine Override is enabled. This should point to a valid Engine executable file.
settings-menu-development-engine-override-path-option-helper = Write Path To Engine Executable
settings-menu-development-engine-override-path-option-label = Engine Path

settings-menu-development-robust-manifest-cache-time-option = Robust Manifest Cache Time
settings-menu-development-robust-manifest-cache-time-option-description = Set the time for which to cache manifest data.

settings-menu-development-max-versions-option = Max Versions
settings-menu-development-max-versions-option-description = Set the maximum number of versions to keep in the version history. Older versions will be removed when this limit is exceeded.

settings-menu-development-max-fork-versions-option = Max Fork Versions
settings-menu-development-max-fork-versions-option-description = Set the maximum number of fork versions to keep in the version history. Older fork versions will be removed when this limit is exceeded.

# Development tab alert

settings-development-tab-alert-title = Development tab alert
settings-development-tab-alert-description = 
    You're trying to access the tab created only for advanced users or development. 
    To proceed, you must agree to the condition that after changing any settings, 
    STARLIGHT does not guarantee that the software will function properly, nor does it guarantee that it will not cause damage to your equipment.

# Ignored

settings-menu-ignored-servers-option = Ignored servers
settings-menu-ignored-servers-option-description = Allows to remove some servers from ignore list.

settings-ignored-servers-option-remove = Remove
# Data

settings-menu-data-category = Data
settings-menu-clear-button = Clear
settings-menu-clear-confirm-yes = Delete
settings-menu-clear-engines-option = Downloaded Engines
settings-menu-clear-engines-option-description = Deletes all downloaded engine versions and modules. They will be downloaded again the next time you join a server.
settings-menu-clear-engines-confirm-title = Delete downloaded engines?
settings-menu-clear-engines-confirm-text = All downloaded engine versions and modules will be deleted. Joining a server will take longer while the engine is downloaded again. This can't be undone.
settings-menu-clear-engines-success = Downloaded engines deleted.
settings-menu-clear-content-option = Game Content
settings-menu-clear-content-option-description = Deletes all downloaded server content. It will be downloaded again the next time you join a server.
settings-menu-clear-content-confirm-title = Delete game content?
settings-menu-clear-content-confirm-text = All downloaded content of every server will be deleted. Joining a server will take longer while its content is downloaded again. This can't be undone.
settings-menu-clear-content-success = Game content deleted.
settings-menu-clear-busy = Wait for the current download to finish and try again.
settings-menu-clear-client-running = Close the running game and try again.
settings-menu-clear-failed = Couldn't delete the data. See the launcher logs for details.

settings-menu-development-client-category = Game client
settings-menu-development-tracy-option = Tracy Profiler
settings-menu-development-tracy-option-description = Launch the game with the Tracy profiler enabled (prof.tracy.enabled). The profiler must be version 0.13.1, newer or older versions won't connect. Costs some performance.
settings-menu-development-tracy-localhost-option = Tracy: localhost only
settings-menu-development-tracy-localhost-option-description = Only accept Tracy connections from this computer. When disabled, Tracy listens on all network interfaces.
settings-menu-development-tracy-launch-option = Tracy: open profiler automatically
settings-menu-development-tracy-launch-option-description = Download Tracy 0.13.1 on first launch and open it already connected to the game. Windows only, on Linux build the profiler yourself.
settings-menu-development-crash-dumps-option = Crash dumps
settings-menu-development-crash-dumps-option-description = Write a memory dump when the game crashes, including native crashes (access violation / SIGSEGV). Open it with dotnet-dump analyze, WinDbg or Visual Studio. A dump can take over a gigabyte. On Linux and macOS a readable .crashreport.json with every thread's stack is written next to it.
settings-menu-development-crash-dumps-retain-option = Crash dumps to keep
settings-menu-development-crash-dumps-retain-option-description = Older dumps are deleted before each launch.
settings-menu-development-crash-dumps-folder-option = Crash dumps folder
settings-menu-development-crash-dumps-folder-option-description = The client log also lists the dump written for a crash.
settings-menu-development-crash-dumps-folder-button = Open
settings-menu-development-cvars-option = Client CVar Overrides
settings-menu-development-cvars-option-description = Extra cvars passed to the game client on launch. Cvars the server replicates to clients are still overridden by the server.
settings-menu-development-cvars-option-helper = One key=value per line or separated by ";", lines starting with # are ignored

# Audio

settings-menu-audio-category = Audio
settings-menu-audio-output-mode-option = Speaker layout
settings-menu-audio-output-mode-option-description = Which speaker setup the game renders sound for. If voices or some sounds are missing, try "Stereo" or "Headphones". Requires the Starlight engine.
settings-menu-audio-output-mode-auto = Automatic
settings-menu-audio-output-mode-stereo = Stereo
settings-menu-audio-output-mode-headphones = Headphones (HRTF)
settings-menu-audio-output-mode-quad = Quadraphonic
settings-menu-audio-output-mode-surround51 = 5.1 Surround
settings-menu-audio-output-mode-surround71 = 7.1 Surround
settings-menu-audio-output-mode-mono = Mono
settings-menu-audio-follow-device-option = Follow system output device
settings-menu-audio-follow-device-option-description = Switch the game audio along when the system default output changes, e.g. when headphones are plugged in. Requires the Starlight engine.
settings-menu-export-option = Export data
settings-menu-export-option-description = Save settings, favorite servers and notes to a file. Accounts, tokens, proxy password and folder paths are not included. Notes are saved as they are.
settings-menu-export-button = Export
settings-menu-export-file-type = Launcher data
settings-menu-export-success = Data saved to { $path }
settings-menu-export-failed = Couldn't save the data, see the launcher log.
settings-menu-import-option = Import data
settings-menu-import-option-description = Load settings, favorite servers and notes from an exported file.
settings-menu-import-button = Import
settings-menu-import-success = Settings imported. Favorites added: { $favorites }, notes imported: { $notes }.
settings-menu-import-proxy-password = Proxy password is not stored in the file, enter it again in the network settings.
settings-menu-import-invalid = This isn't a launcher data file, or it is damaged. Nothing was changed.
settings-menu-import-newer = This file was made by a newer launcher version. Update the launcher and try again.
settings-menu-import-failed = Couldn't import the data, see the launcher log.
import-trust-dialog-cdn-title = Trust new CDN keys?
import-trust-dialog-cdn-body = This file adds CDNs with public keys the launcher doesn't know. The owner of such a key can run their own code on your computer. Trust them only if you got the keys from the CDN owner directly. Without them, everything else is imported and your current CDN list stays.
import-trust-dialog-trust = Trust and import
import-trust-dialog-cdn-skip = Import without CDNs
import-trust-dialog-source-title = Trust new local server sources?
import-trust-dialog-source-body = This file adds sources of local server builds the launcher doesn't know. These builds are unsigned and run without a sandbox, so the owner of such a source can run their own code on your computer once you start the server. Trust only sources you know. Without them, everything else is imported and your current source list stays.
import-trust-dialog-source-skip = Import without sources
settings-menu-diagnostics-bundle-option = Collect diagnostics
settings-menu-diagnostics-bundle-option-description = Pack recent game and launcher logs, crash reports, system and GPU info into one zip for the developers. Logs contain your username and the servers you joined.
settings-menu-diagnostics-bundle-button = Collect
settings-menu-diagnostics-bundle-success = Diagnostics saved to { $path }
settings-menu-diagnostics-bundle-failed = Couldn't collect diagnostics, see the launcher log.
client-diagnostics-title = Running game
client-diagnostics-running = Client PID { $pid }. Live .NET runtime counters, like dotnet-counters.
client-diagnostics-not-running = The game isn't running.
client-diagnostics-dump-button = Dump now
client-diagnostics-dump-hint = A dump freezes the game for a few seconds while it's written. Use it for hangs and memory issues; crashes are caught by the crash dumps option.
client-diagnostics-dump-success = Dump saved to { $path }
client-diagnostics-dump-failed = Couldn't dump the game, see the launcher log.
client-diagnostics-cpu = CPU usage
client-diagnostics-working-set = Working set
client-diagnostics-gc-heap = GC heap size
client-diagnostics-alloc-rate = Allocation rate
client-diagnostics-time-in-gc = Time in GC
client-diagnostics-gen0 = Gen 0 collections
client-diagnostics-gen1 = Gen 1 collections
client-diagnostics-gen2 = Gen 2 collections
client-diagnostics-threadpool-queue = Thread pool queue
client-diagnostics-threadpool-threads = Thread pool threads
client-diagnostics-lock-contention = Lock contentions
client-diagnostics-exceptions = Exceptions

# Network

settings-menu-network-category = Network
settings-menu-proxy-option = Proxy
settings-menu-proxy-option-description = Used for the server list, sign-in and downloads. Custom proxy is also passed to the game and local server for their web requests. Game connection itself always goes directly, as do addresses in your local network. Ping is not measured for servers reached through a proxy.
settings-menu-proxy-mode-system = System
settings-menu-proxy-mode-none = No proxy
settings-menu-proxy-mode-custom = Custom
settings-menu-proxy-address = Address
settings-menu-proxy-address-helper = For example socks5://127.0.0.1:1080. Supported: http, https, socks4, socks4a, socks5.
settings-menu-proxy-address-invalid = Enter an address with a port, for example socks5://127.0.0.1:1080
settings-menu-proxy-username = Username (optional)
settings-menu-proxy-password = Password (optional)
settings-menu-proxy-save = Save and use
settings-menu-proxy-saved = Proxy saved
settings-menu-proxy-save-failed = Could not encrypt the proxy password, nothing was saved

# Content

settings-menu-content-category = Content
settings-menu-downloads-category = Downloads
settings-menu-download-speed-limit-option = Download Speed Limit (KB/s)
settings-menu-download-speed-limit-option-description = Caps how fast server content, engines and modules are downloaded, so the launcher doesn't take your whole connection. 0 means no limit.
settings-menu-preload-favorites-option = Preload Favorite Servers
settings-menu-preload-favorites-option-description = While the launcher is idle, downloads updates of your favorite servers in the background, so connecting to them is instant. Only servers whose privacy policy you have accepted are preloaded.
settings-menu-preload-schedule-option = Preload on Schedule
settings-menu-preload-schedule-option-description = Preloads only during the chosen hours (local time). If the end is earlier than the start, the window lasts until the next day. An unfinished download continues the next time.
settings-menu-preload-schedule-start = Preload Schedule Start
settings-menu-preload-schedule-end = Preload Schedule End
settings-time-range-from = From
settings-time-range-to = To
settings-time-range-invalid = Enter a time, for example 23:30
settings-menu-preload-speed-limit-option = Preload Speed Limit (KB/s)
settings-menu-preload-speed-limit-option-description = Caps only background preloading. The overall download speed limit still applies. 0 means no separate limit.
settings-menu-preload-metered-option = Pause on Metered Connection
settings-menu-preload-metered-option-description = Doesn't preload while the system reports the connection as metered, such as mobile data or a phone hotspot.
settings-menu-storage-category = Storage
settings-storage-option = Disk Usage
settings-storage-option-description = How much space downloaded content takes for each server fork, and each engine version and module.
settings-storage-refresh = Refresh
settings-storage-content-section = Server content · { $size }
settings-storage-content-empty = No server content downloaded yet.
settings-storage-unknown-fork = Unknown fork
settings-storage-fork-versions = Versions: { $count }
settings-storage-shared-note = Files shared between forks are counted for each of them, so the sum can be larger than the database.
settings-storage-engines-section = Engines and modules · { $size }
settings-storage-engines-empty = No engines downloaded yet.
settings-storage-engine = Engine
settings-menu-verify-content-option = Verify and Repair Content
settings-menu-verify-content-option-description = Checks every downloaded file against its hash and removes broken ones. Server versions that used them will be downloaded again on the next join. Can take a few minutes.
settings-menu-verify-content-button = Verify
settings-menu-verify-content-ok = No problems found, { $count } files checked.
settings-menu-verify-content-repaired = Repaired: { $corrupt } broken files removed, { $versions } server versions will be downloaded again, { $orphans } leftover entries cleaned up.
settings-menu-verify-content-rebuilt = The content database was damaged and has been recreated. Server content will be downloaded again on the next join.
settings-menu-verify-content-failed = Couldn't verify the content. See the launcher logs for details.
settings-menu-verify-content-cancelled = Content check cancelled.

settings-menu-verify-engines-option = Verify and Repair Engines
settings-menu-verify-engines-option-description = Checks downloaded engines and modules against their hashes and removes broken ones. They will be downloaded again on the next join. Modules installed by older launcher versions can't be checked, so they are left as is.
settings-menu-verify-engines-button = Verify
settings-menu-verify-engines-ok = No problems found. Engines checked: { $engines }, modules: { $modules }.
settings-menu-verify-engines-repaired = Repaired. Will be downloaded again on the next join: engines - { $engines }, modules - { $modules }. Leftovers cleaned up: { $leftovers }.
settings-menu-verify-engines-unverified = Modules without hashes, left unchecked: { $modules }.
settings-menu-verify-engines-failed = Couldn't verify the engines. See the launcher logs for details.
settings-menu-verify-engines-cancelled = Engine check cancelled.

settings-menu-compact-content-option = Compact Database
settings-menu-compact-content-option-description = Returns space left in the content database by deleted files to the disk. Downloaded content is kept. Will free up: { $size }.
settings-menu-compact-content-option-description-measuring = Measuring how much space can be freed...
settings-menu-compact-content-option-description-empty = The content database has no unused space, nothing to compact.
settings-menu-compact-content-button = Compact
settings-menu-compact-content-success = Database compacted, freed up: { $size }.
settings-menu-compact-content-no-space = Not enough free disk space to compact the database, { $size } needed.
settings-menu-compact-content-cancelled = Database compaction cancelled.
settings-menu-compact-content-failed = Couldn't compact the database. See the launcher logs for details.
