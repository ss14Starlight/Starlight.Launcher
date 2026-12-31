# Errors/Warnings

auth-menu-token-verify-warning = The token could not be verified: { $ex }
auth-menu-token-verify-offline = Could not reach the auth server. Using the saved session.
auth-menu-session-expired-warning = Your session has expired. Please log in again.
auth-menu-discord-login-error = Discord login canceled or expired.
auth-menu-discord-connect-fail = Failed to connect Discord.
auth-menu-enter-info-error = Enter your username and password.
auth-menu-incorrect-info-error = Incorrect username or password.
auth-menu-unconfirmed-info-error = Your account has not been verified. Please check your email.
auth-menu-tfa-required-error = Enter your two-factor authentication code.
auth-menu-account-blocked-error = Account blocked.
auth-menu-tfa-invalid-error = Invalid two-factor authentication code.
auth-menu-no-server-error = No auth server selected. Choose one in the settings.
auth-menu-server-unreachable-error = Couldn't reach the auth server. Check your connection and try again.
auth-menu-server-unknown-error = The auth server returned an unknown error. Try again later.
auth-menu-server-invalid-response-error = The auth server sent an invalid response. Try again later.
auth-menu-link-not-found-error = The account to link was not found.
auth-menu-link-verify-error = Couldn't verify the SS14 account with the Starlight server.
auth-menu-link-refused-error = The Starlight server refused the link (code { $status }).
auth-menu-link-partial-error = Only part of the logins were linked: { $reason }
auth-menu-steam-login-error = Steam login canceled or expired.
auth-menu-steam-connect-fail = Failed to connect Steam.
auth-menu-oauth-not-selected-error = You are signed in, but the account couldn't be selected.
auth-menu-oauth-other-player-error = This { $provider } account is linked to a different player on the server.
auth-menu-oauth-browser-error = Couldn't open the browser to log in.
auth-menu-oauth-link-required-error = Your { $provider } account isn't linked to your player. Link it on the website and try again.
auth-menu-oauth-failed-error = Couldn't log in via { $provider }.
auth-menu-oauth-user-error = Couldn't get your { $provider } account details (code { $status }). Try again later.
auth-menu-username-empty-error = The username is empty.
auth-menu-username-unusable-error = The username has no usable characters.
auth-menu-username-short-error = The username is too short, it needs at least { $min } characters.
auth-menu-username-latin-error = The username doesn't contain enough Latin letters.
auth-menu-forgot-notvalid-email-error = Enter valid email.

auth-menu-register-username-missing = Enter your username
auth-menu-register-invalid-email = Please enter a valid email address
auth-menu-register-too-short-pass = The password must be at least 8 characters long
auth-menu-register-dont-match-pass = The passwords do not match

# Snackbars(not including errors/warnings)

auth-menu-account-deleted = Account { $account } deleted.
auth-menu-discord-linked-status = Discord linked to { $account }.
auth-menu-steam-linked-status = Steam linked to { $account }.
auth-menu-discord-renewed = Discord session renewed.
auth-menu-steam-renewed = Steam session renewed.
auth-menu-attach-login-error = The browser login didn't finish in time. Please try again and complete it within 5 minutes.
auth-menu-attach-connect-fail = Couldn't reach the Starlight auth server. Check your connection and try again.
auth-menu-welcome-message = Welcome, { $username }!
auth-menu-email-resent = The email has been resent.
auth-menu-email-resent-info = To resend, enter your email address in the username field.
auth-menu-register-success = Registration was successful! You can now log in.
auth-menu-register-required-confirmation = Registration was successful! An email has been sent to { $email } to confirm your account.

# Statuses

auth-menu-online-status = Online
auth-menu-expired-status = The session has expired
auth-menu-unsure-status = Checking...
auth-menu-unreachable-status = Could not reach the auth server
auth-menu-ss14-expired-status = SS14 session expired, log in again

# Account List

auth-menu-accounts-mode = Accounts
auth-menu-active-chip = Active
auth-menu-no-accounts = You haven't added any accounts yet.
auth-menu-no-accounts-hint = Press "Add Account" to login or register in system
auth-menu-discord-linked-tooltip = Discord linked
auth-menu-steam-linked-tooltip = Steam linked
auth-menu-login-again-button = Login again
auth-menu-ss14-relogin-button = Log in to SS14 again
auth-menu-select-button = Select
auth-menu-link-discord-button = Link Discord
auth-menu-add-account-button = Add Account
auth-menu-delete-account-button = Delete Account

# SignIn

auth-menu-signin-login-again = Log in again
auth-menu-signin-login = Log in
auth-menu-signin-status-busy = Login...
auth-menu-signin-status-wait = Sign In

# General Entries

auth-menu-username-label = Username
auth-menu-email-label = Email
auth-menu-password-label = Password
auth-menu-confirm-label = Confirm Password
auth-menu-2fa-label = 2FA Code
auth-menu-resend-confirmation = Resend the confirmation email
auth-menu-signin-method-discord = Login with Discord
auth-menu-signin-method-steam = Login with Steam
auth-menu-signin-forgot-password = Forgot your password?
auth-menu-signin = Sign In

# Registration

auth-menu-registration = Registration
auth-menu-registration-status-busy = Registration...
auth-menu-registration-status-wait = Sign up

auth-menu-registration-disabled-title = Registration disabled
auth-menu-registration-disabled-hint = 
    At this time, the official developer has denied the request for a restoration of the registration API.
    Please use Discord to register or visit the official SS14 website.

auth-menu-registration-back-to-signin = Back to Sign In

# ForgotPassword

auth-menu-forgotpassword = Password Recovery
auth-menu-forgotpassword-alert = If an account with that email address exists, password reset instructions have been sent to it.
auth-menu-enter-email-label = Enter the email address associated with your account.
auth-menu-forgotpassword-status-busy = Sending...
auth-menu-forgotpassword-status-wait = Send

# Link

auth-menu-can-play-no-discord = Can play without Discord
auth-menu-link-account-button = Link account
auth-menu-needs-discord = Requires auth via Discord
auth-menu-link-account-title = Account Linking
auth-menu-link-account-hint     = Log in to your authentication server account to play without Discord
auth-menu-link-account-confirm  = Link
auth-menu-link-account-busy     = Linking...
auth-menu-account-linked        = The { $account } account was linked

# NullLink profile

auth-menu-link-steam-button = Link Steam
auth-profile-make-active = Play on this account
auth-profile-refresh = Refresh
auth-profile-user-id = Account ID
auth-profile-total-playtime = Total playtime
auth-profile-servers-played = Servers
auth-profile-achievements-count = Achievements
auth-profile-top-role = Top role
auth-profile-duration-m = { $minutes }m
auth-profile-duration-hm = { $hours }h { $minutes }m
auth-profile-playtime-title = Playtime by server
auth-profile-playtime-empty = NullLink has no playtime recorded for this account yet.
auth-profile-server-offline = Server is offline or no longer listed
auth-profile-more-roles = +{ $count } more
auth-profile-less-roles = Show less
auth-profile-achievements-title = Achievements
auth-profile-achievements-empty = No achievements unlocked yet.
auth-profile-achievement-by = { $character } on { $server }
auth-profile-achievement-server = On { $server }
auth-profile-resources-title = Resources
auth-profile-not-linked-title = NullLink profile is not available
auth-profile-not-linked-hint = NullLink recognizes players by their Starlight session. Link Discord or Steam to this account to see its playtime and achievements.
auth-profile-unauthorized-title = Session expired
auth-profile-unauthorized-hint = Log in again to load the NullLink profile.
auth-profile-unavailable-title = Could not load the profile
auth-profile-unavailable-hint = NullLink is unreachable right now. Try again in a moment.
auth-profile-retry = Try again

# Sessions

auth-sessions-title = Active sessions
auth-sessions-hint = Devices signed in through Discord or Steam. SS14 password logins on other devices are not listed: the SS14 auth server does not report them.
auth-sessions-current = This launcher
auth-sessions-unknown-platform = Unknown device
auth-sessions-dates = Signed in { $created }, last renewed { $renewed }
auth-sessions-renewed = Last renewed { $renewed }
auth-sessions-empty = No active sessions.
auth-sessions-revoke = End session
auth-sessions-revoke-current-confirm = This session belongs to this launcher. You will have to sign in again to use it here.
auth-sessions-revoke-all = Sign out everywhere
auth-sessions-revoke-all-confirm = All Discord and Steam sessions will end on every device, and the account will be removed from this launcher together with its SS14 login. Links to Discord and Steam stay. SS14 password logins on other devices are not affected, change the password to end them.
auth-sessions-revoked = Session ended.
auth-sessions-revoked-all = Signed out on all devices.
auth-sessions-error-unauthorized = Session expired. Log in again to manage sessions.
auth-sessions-error-unavailable = Could not reach the session service. Try again in a moment.
