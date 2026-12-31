# Errors/Warnings

auth-menu-token-verify-warning = Impossibile verificare il token: { $ex }
auth-menu-token-verify-offline = Server di autenticazione irraggiungibile. Uso la sessione salvata.
auth-menu-session-expired-warning = Sessione scaduta. Accedi di nuovo.
auth-menu-discord-login-error = Login con discord scaduto o annullato.
auth-menu-discord-connect-fail = Impossibile connettersi a discord.
auth-menu-enter-info-error = Inserisci username e password.
auth-menu-incorrect-info-error = Username o password non corretti.
auth-menu-unconfirmed-info-error = Il tuo account non è verificato. Controlla la tua email.
auth-menu-tfa-required-error = Inserisci il codice di autenticazione a due fattori.
auth-menu-account-blocked-error = Account bloccato.
auth-menu-tfa-invalid-error = Codice di autenticazione a due fattori non valido.
auth-menu-no-server-error = Nessun server di autenticazione selezionato. Scegline uno nelle impostazioni.
auth-menu-server-unreachable-error = Impossibile raggiungere il server di autenticazione. Controlla la connessione e riprova.
auth-menu-server-unknown-error = Il server di autenticazione ha restituito un errore sconosciuto. Riprova più tardi.
auth-menu-server-invalid-response-error = Il server di autenticazione ha inviato una risposta non valida. Riprova più tardi.
auth-menu-link-not-found-error = L'account da collegare non è stato trovato.
auth-menu-link-verify-error = Impossibile verificare l'account SS14 con il server Starlight.
auth-menu-link-refused-error = Il server Starlight ha rifiutato il collegamento (codice { $status }).
auth-menu-link-partial-error = Solo una parte degli accessi è stata collegata: { $reason }
auth-menu-steam-login-error = Accesso con Steam annullato o scaduto.
auth-menu-steam-connect-fail = Impossibile connettersi a Steam.
auth-menu-oauth-not-selected-error = Accesso effettuato, ma non è stato possibile selezionare l'account.
auth-menu-oauth-other-player-error = Questo account { $provider } è collegato a un altro giocatore sul server.
auth-menu-oauth-browser-error = Impossibile aprire il browser per accedere.
auth-menu-oauth-link-required-error = Il tuo account { $provider } non è collegato al tuo giocatore. Collegalo sul sito e riprova.
auth-menu-oauth-failed-error = Impossibile accedere tramite { $provider }.
auth-menu-oauth-user-error = Impossibile ottenere i dati dell'account { $provider } (codice { $status }). Riprova più tardi.
auth-menu-username-empty-error = Il nome utente è vuoto.
auth-menu-username-unusable-error = Il nome utente non contiene caratteri utilizzabili.
auth-menu-username-short-error = Il nome utente è troppo corto, servono almeno { $min } caratteri.
auth-menu-username-latin-error = Il nome utente non contiene abbastanza lettere latine.
auth-menu-forgot-notvalid-email-error = Inserisci un email valida.

auth-menu-register-username-missing = Inserisci il tuo username
auth-menu-register-invalid-email = Inserisci un indirizzo email valido
auth-menu-register-too-short-pass = La password deve contenere almeno 8 caratteri
auth-menu-register-dont-match-pass = Le password non coincidono

# Snackbars(not including errors/warnings)

auth-menu-account-deleted = Account { $account } eliminato.
auth-menu-discord-linked-status = Discord collegato a { $account }.
auth-menu-steam-linked-status = Steam collegato a { $account }.
auth-menu-discord-renewed = Sessione Discord aggiornata.
auth-menu-steam-renewed = Sessione Steam aggiornata.
auth-menu-attach-login-error = L'accesso dal browser non è stato completato in tempo. Riprova e completalo entro 5 minuti.
auth-menu-attach-connect-fail = Impossibile contattare il server di autenticazione Starlight. Controlla la connessione e riprova.
auth-menu-welcome-message = Bentornato/a, { $username }!
auth-menu-email-resent = Un altra email è stata spedita.
auth-menu-email-resent-info = Per ri-mandare, inserisci il tuo indirizzo email nel campo username.
auth-menu-register-success = Registrazione avvenuta con successo! Ora puoi accedere.
auth-menu-register-required-confirmation = Registrazione avvenuta con successo! Un email è stata mandata a { $email } per confermare il tuo account.

# Statuses

auth-menu-online-status = Online
auth-menu-expired-status = Sessione scaduta
auth-menu-unsure-status = Verificando...
auth-menu-unreachable-status = Server di autenticazione irraggiungibile
auth-menu-ss14-expired-status = Sessione SS14 scaduta, accedi di nuovo

# Account List

auth-menu-accounts-mode = Account
auth-menu-active-chip = Attivo
auth-menu-no-accounts = Non hai aggiunto nessun account.
auth-menu-no-accounts-hint = Usa "Aggiungi Account" per accedere o registrarti
auth-menu-discord-linked-tooltip = Discord collegato
auth-menu-steam-linked-tooltip = Steam collegato
auth-menu-login-again-button = Accedi di nuovo
auth-menu-ss14-relogin-button = Accedi di nuovo a SS14
auth-menu-select-button = Seleziona
auth-menu-link-discord-button = Collega a Discord
auth-menu-add-account-button = Aggiungi Account
auth-menu-delete-account-button = Elimina Account

# SignIn

auth-menu-signin-login-again = Accedi di nuovo
auth-menu-signin-login = Accedi
auth-menu-signin-status-busy = Accedi...
auth-menu-signin-status-wait = Accedi

# General Entries

auth-menu-username-label = Username
auth-menu-email-label = Email
auth-menu-password-label = Password
auth-menu-confirm-label = Conferma Password
auth-menu-2fa-label = Codice 2FA
auth-menu-resend-confirmation = Ri-manda email ti conferma
auth-menu-signin-method-discord = Accedi con discord
auth-menu-signin-method-steam = Accedi con Steam
auth-menu-signin-forgot-password = Password dimenticata?
auth-menu-signin = Accedi

# Registration

auth-menu-registration = Registrati
auth-menu-registration-status-busy = Registrazione...
auth-menu-registration-status-wait = Registrati

auth-menu-registration-disabled-title = Registrazione disattivata
auth-menu-registration-disabled-hint =
    Al momento lo sviluppatore ufficiale ha rifiutato la richiesta di ripristinare l'API di registrazione.
    Usa Discord per registrarti o visita il sito ufficiale di SS14.

auth-menu-registration-back-to-signin = Torna all'accesso

# ForgotPassword

auth-menu-forgotpassword = Recupero Password
auth-menu-forgotpassword-alert = Se un account collegato a questo indirizzo email esiste, le istruzioni per il recupero della password sono state mandate.
auth-menu-enter-email-label = Inserisci l'indirizzo email associato al tuo account.
auth-menu-forgotpassword-status-busy = Invio...
auth-menu-forgotpassword-status-wait = Invia

# Link

auth-menu-can-play-no-discord = Giocabile senza discord
auth-menu-link-account-button = Collega account
auth-menu-needs-discord = Richiede autenticazione via Discord
auth-menu-link-account-title = Collegamento account
auth-menu-link-account-hint     = Accedi con il tuo account del server di autenticazione per giocare senza Discord
auth-menu-link-account-confirm  = Collega
auth-menu-link-account-busy     = Collegamento...
auth-menu-account-linked        = L'account { $account } è collegato

# NullLink profile

auth-menu-link-steam-button = Collega Steam
auth-profile-make-active = Gioca con questo account
auth-profile-refresh = Aggiorna
auth-profile-user-id = ID account
auth-profile-total-playtime = Tempo di gioco totale
auth-profile-servers-played = Server
auth-profile-achievements-count = Obiettivi
auth-profile-top-role = Ruolo preferito
auth-profile-duration-m = { $minutes }m
auth-profile-duration-hm = { $hours }h { $minutes }m
auth-profile-playtime-title = Tempo di gioco per server
auth-profile-playtime-empty = NullLink non ha ancora registrato tempo di gioco per questo account.
auth-profile-server-offline = Il server è offline o non è più in lista
auth-profile-more-roles = +{ $count } altri
auth-profile-less-roles = Mostra meno
auth-profile-achievements-title = Obiettivi
auth-profile-achievements-empty = Nessun obiettivo sbloccato.
auth-profile-achievement-by = { $character } su { $server }
auth-profile-achievement-server = Su { $server }
auth-profile-resources-title = Risorse
auth-profile-not-linked-title = Profilo NullLink non disponibile
auth-profile-not-linked-hint = NullLink riconosce i giocatori dalla loro sessione Starlight. Collega Discord o Steam a questo account per vedere tempo di gioco e obiettivi.
auth-profile-unauthorized-title = Sessione scaduta
auth-profile-unauthorized-hint = Accedi di nuovo per caricare il profilo NullLink.
auth-profile-unavailable-title = Impossibile caricare il profilo
auth-profile-unavailable-hint = NullLink non è raggiungibile al momento. Riprova tra poco.
auth-profile-retry = Riprova

# Sessioni

auth-sessions-title = Sessioni attive
auth-sessions-hint = Dispositivi con accesso tramite Discord o Steam. Gli accessi con password SS14 su altri dispositivi non sono elencati: il server di autenticazione SS14 non li comunica.
auth-sessions-current = Questo launcher
auth-sessions-unknown-platform = Dispositivo sconosciuto
auth-sessions-dates = Accesso { $created }, ultimo rinnovo { $renewed }
auth-sessions-renewed = Ultimo rinnovo { $renewed }
auth-sessions-empty = Nessuna sessione attiva.
auth-sessions-revoke = Termina sessione
auth-sessions-revoke-current-confirm = Questa sessione appartiene a questo launcher. Per usarla di nuovo qui dovrai accedere un'altra volta.
auth-sessions-revoke-all = Esci ovunque
auth-sessions-revoke-all-confirm = Tutte le sessioni Discord e Steam verranno terminate su ogni dispositivo e l'account verrà rimosso da questo launcher insieme al suo accesso SS14. I collegamenti a Discord e Steam restano. Gli accessi con password SS14 su altri dispositivi non vengono toccati, cambia la password per terminarli.
auth-sessions-revoked = Sessione terminata.
auth-sessions-revoked-all = Disconnesso da tutti i dispositivi.
auth-sessions-error-unauthorized = Sessione scaduta. Accedi di nuovo per gestire le sessioni.
auth-sessions-error-unavailable = Servizio sessioni non raggiungibile. Riprova tra poco.
