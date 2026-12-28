# Categories

settings-menu-general-category = Generale
settings-menu-game-category = Gioco
settings-menu-logs-category = Log
settings-menu-updates-category = Aggiornamenti
settings-menu-servers-category = Server
settings-menu-appearance-category = Aspetto
settings-menu-server-list-category = Lista server
settings-menu-tray-category = Tray
settings-menu-development-category = Sviluppatore
settings-menu-discord-rpc-category = Rich Presence
settings-menu-ignored-category = Ignorati

# General

settings-menu-reset-option = Ripristina impostazioni
settings-menu-reset-confirm-title = Ripristina alle impostazioni predefinite
settings-menu-reset-confirm-text = Vuoi ripristinare le impostazioni ai valori predefiniti?
settings-menu-reset-confirm-yes = Sì
settings-menu-reset-confirm-cancel = Annulla

settings-menu-language-option = Lingua
settings-menu-language-option-description = Seleziona la lingua per l'app.
settings-menu-language-option-system = Sistema

settings-menu-multiple-clients-option = Impedisci client multipli
settings-menu-multiple-clients-option-description = Impedisce il gioco di avviarsi in più finestre alla volta.
settings-menu-claim-game-links-option = Apri qui i link ss14://
settings-menu-claim-game-links-option-description = I link ai server si aprono in questo launcher, anche se è installato quello ufficiale: vengono acquisiti a ogni avvio. Se disattivato, tornano al launcher precedente.
settings-menu-ready-to-run-option = Avvio del gioco più rapido
settings-menu-ready-to-run-option-description = Usa il codice .NET precompilato all'avvio del gioco. Se disattivato, tutto il codice viene compilato da zero a ogni avvio, che diventa più lento. Si applica dal prossimo avvio.

settings-menu-prereleases-option = Aggiornamenti pre-release
settings-menu-prereleases-option-description = Propone le versioni di prova del launcher. Potrebbero essere instabili.

settings-menu-data-folder-option = Cartella dati
settings-menu-data-folder-option-description = Seleziona la cartella che verrà usata per salvare i dati.
settings-menu-data-folder-no-access-title = Nessun accesso alla cartella
settings-menu-data-folder-no-access-text = Il launcher non può scrivere in "{ $path }". Probabilmente questa cartella richiede i permessi di amministratore, quindi il download e l'aggiornamento dei file di gioco non riusciranno. Scegli un'altra cartella.

settings-menu-logs-folder-option = Cartella dei log
settings-menu-logs-folder-option-description = Seleziona la cartella che verrà usata per salvare i log.

settings-menu-logs-split-mode-option = Divisione dei log
settings-menu-logs-split-mode-option-description = Determina come i log vengono divisi in file separati.

settings-menu-logs-combine-streams-option = Unisci i flussi dei log
settings-menu-logs-combine-streams-option-description = Unisce i flussi stdout e stderr in un unico file di log.

settings-menu-log-retain-amount-option = Numero di log da conservare
settings-menu-log-retain-amount-option-description = Determina quanti file di log conservare.

settings-menu-log-max-size-option = Limite dimensione log (MB)
settings-menu-log-max-size-option-description = Quanto spazio su disco possono occupare in totale i log del client. Se superato, le voci più vecchie vengono eliminate. 0 significa nessun limite.

settings-menu-update-option = Controlla aggiornamenti
settings-menu-update-latest = Hai già l'ultima versione.
settings-menu-update-found = La versione { $latest } è disponibile!
settings-menu-update-download = Scarica

# Servers

settings-menu-hub-list-option = Lista Hub
settings-menu-hub-list-option-description = Gestisci la lista delle hub.
settings-menu-hub-list-option-add-tooltip = Aggiungi hub
settings-menu-hub-list-option-empty-values = Nessuna hub configurata. Premi + per aggiungerne una.
settings-menu-hub-list-option-text-label = Indirizzo dell'hub

settings-menu-auth-list-option = Lista server di autenticazione
settings-menu-auth-list-option-description = Gestisci la lista di autenticazioni e cambia il server di autenticazione selezionato
settings-menu-auth-list-option-add-tooltip = Aggiungi server di autenticazione
settings-menu-auth-list-option-empty-values = Nessun server di autenticazione configurato. Premi + per aggiungerne uno.
settings-menu-auth-list-option-text-label = Indirizzo (URL) server di autenticazione
settings-menu-auth-selected = Server di autenticazione attuale

settings-menu-deauth-onchange-option = Disconnetti su cambio
settings-menu-deauth-onchange-option-description = Vuoi essere disconnesso dall'account attuale quando cambi server di autenticazione?

settings-cdns-option = CDN
settings-cdns-option-description = Gestisci la lista dei server CDN usati per scaricare il motore del client.
settings-cdns-option-add = Aggiungi CDN
settings-cdns-option-empty = Nessun CDN configurato. Premi + per aggiungerne uno.
settings-cdns-option-name-label = Nome CDN
settings-cdns-option-important-tooltip = Importante
settings-cdns-option-enabled-tooltip = Abilitato
settings-cdns-option-key-label = Chiave pubblica CDN
settings-cdns-option-mirrors-label = Mirror CDN
settings-cdns-option-add-mirror = Aggiungi mirror CDN
settings-cdns-option-important-warning-title = Avviso di modifica importante
settings-cdns-option-important-warning-body =
    Stai per modificare un server CDN contrassegnato come importante.
    Questa azione interromperà alcune funzioni dell'applicazione.
    Assicurati di sapere cosa stai facendo.
settings-cdns-option-important-warning-hint =
    Questo interromperà l'autenticazione con Discord.
    Procedi con cautela.
settings-cdns-option-important-warning-cancel = Annulla
settings-cdns-option-important-warning-confirm = Conferma
settings-cdns-option-key-unlock-tooltip = Sblocca la modifica delle chiavi pubbliche
settings-cdns-option-key-lock-tooltip = Blocca la modifica delle chiavi pubbliche
settings-cdns-option-key-unlock-warning-title = Modificare le chiavi pubbliche dei CDN?
settings-cdns-option-key-unlock-warning = Le chiavi pubbliche decidono di quali build del motore si fida il launcher. Aggiungi solo chiavi ricevute direttamente dal proprietario del CDN: una chiave sbagliata blocca il download del motore, e una chiave di qualcuno di cui non ti fidi gli permette di eseguire il proprio codice sul tuo computer. Cambiare la chiave del CDN Starlight interrompe l'accesso con Discord e Steam.

# Appearance

settings-menu-theme-option = Tema
settings-menu-theme-option-description = Seleziona un tema per l'app.

settings-menu-navigation-bar-option = Posizione barra di navigazione
settings-menu-navigation-bar-option-description = Seleziona la posizione della barra di navigazione.

settings-menu-animated-background-option = Sfondo animato
settings-menu-animated-background-option-description = Stelle in movimento sullo sfondo e voli della telecamera tra le pagine. Disattivandolo si risparmia CPU mentre il launcher è aperto.
settings-menu-holiday-themes-option = Temi festivi
settings-menu-holiday-themes-option-description = Passa a un tema dedicato durante le feste e i giorni della memoria. Disattivandolo il tema scelto resta tutto l'anno.

settings-menu-bottom-search-option = Ricerca sotto
settings-menu-bottom-search-option-description = Posiziona la barra di ricerca al di sotto della barra degli strumenti (quando la barra tag e ricerca sono insieme).

settings-menu-bottom-search-bar-option = Barra di ricerca sotto
settings-menu-bottom-search-bar-option-description = Posiziona la barra di ricerca sotto la lista dei server.

settings-menu-bottom-tags-bar-option = Barra dei tag sotto
settings-menu-bottom-tags-bar-option-description = Posiziona la barra dei tag sotto la lista dei server.

settings-menu-tags-bar-open-option = Barra dei tag aperta
settings-menu-tags-bar-open-option-description = Vuoi che la barra dei tag sia aperta fin da subito?
settings-menu-round-info-collapsed-option = Info sul round nella riga
settings-menu-round-info-collapsed-option-description = Mostra mappa, modalità e id del round direttamente nella riga del server, senza espanderla.

# Tray

settings-menu-tray-collapse-start-option = Nascondi all'avvio
settings-menu-tray-collapse-start-option-description = L'app si avvia minimizzata nella barra delle applicazioni.

settings-menu-tray-collapse-run-option = Nascondi in gioco
settings-menu-tray-collapse-run-option-description = Minimizza l'app nella barra delle applicazioni mentre sei in gioco.

settings-menu-tray-uncollapse-end-option = Ingrandisci a fine gioco
settings-menu-tray-uncollapse-end-option-description = Riapre l'app dalla barra delle applicazioni quando chiudi il gioco.

settings-menu-tray-collapse-close-option = Nascondi su chiusura
settings-menu-tray-collapse-close-option-description = Minimizza l'app nella barra delle applicazioni quando la chiudi.

settings-menu-tray-collapse-minimize-option = Nascondi su Riduci a icona
settings-menu-tray-collapse-minimize-option-description = Minimizza l'app nella barra delle applicazioni quando la riduci a icona.

# Discord RPC

settings-menu-discord-presence-option = Discord Presence
settings-menu-discord-presence-option-description = Mostra il tuo stato su Discord.

settings-menu-discord-presence-buttons-option = Mostra pulsanti nello stato
settings-menu-discord-presence-buttons-option-description = Vuoi mostrare il pulsante "Scarica" e altri pulsanti "pubblicitari" nella Discord Rich Presence?

settings-menu-discord-presence-states-option = Stati della presenza
settings-menu-discord-presence-states-option-description = Puoi gestire i diversi stati e la loro priorità per cambiare la tua Discord Presence.

# Development(Advanced)

settings-menu-development-gles-option = Modalità Compatibilità (GLES2)
settings-menu-development-gles-option-description = Abilita la modalità compatibilità per i dispositivi con hardware grafico più vecchio. Può ridurre le prestazioni sui sistemi moderni.

settings-menu-development-signing-option = Disabilita Engine Signature Verification
settings-menu-development-signing-option-description = Disabilita il controllo della firma sui file del motore. Funzione intesa per scopi di sviluppo e potrebbe porre rischi di sicurezza se abilitata in luoghi di produzione.(Funziona solo con configurazioni di debug)

settings-menu-development-engine-override-option = Override Motore
settings-menu-development-engine-override-option-description = Sovrascrive il percorso di eseguibili predefinito del motore. Funzione intesa per scopi di sviluppo e potrebbe causare problemi se impostata incorrettamente.

settings-menu-development-engine-override-path-option = Percorso Override Motore
settings-menu-development-engine-override-path-option-description = Il percorso per il file eseguibile da usare quando Override Motore è abilitato. Dovrebbe indicare un file eseguibile del motore valido.
settings-menu-development-engine-override-path-option-helper = Inserisci il percorso dell'eseguibile del motore
settings-menu-development-engine-override-path-option-label = Percorso del motore

settings-menu-development-robust-manifest-cache-time-option = Robust Manifest Cache Time
settings-menu-development-robust-manifest-cache-time-option-description = Seleziona il tempo per cui conservare i dati del manifesto.

settings-menu-development-max-versions-option = Max Versions
settings-menu-development-max-versions-option-description = Seleziona il numero massimo di versioni da mantenere nella cronologia delle versioni. Le versioni più vecchie saranno rimosse quando questo limite viene superato.

settings-menu-development-max-fork-versions-option = Max Fork Versions
settings-menu-development-max-fork-versions-option-description = Seleziona il numero massimo di versioni Fork da mantenere nella cronologia delle versioni. Le versioni Fork più vecchie saranno rimosse quando questo limite viene superato.

# Development tab alert

settings-development-tab-alert-title = Avviso scheda sviluppatore
settings-development-tab-alert-description =
    Stai cercando di accedere a una scheda pensata solo per utenti esperti o per lo sviluppo.
    Per procedere, devi accettare la condizione che, dopo aver modificato qualsiasi impostazione,
    STARLIGHT non garantisce il corretto funzionamento del software, né garantisce che non causi danni al tuo hardware.

# Ignored

settings-menu-ignored-servers-option = Server ignorati
settings-menu-ignored-servers-option-description = Permette di rimuovere alcuni server dalla lista degli ignorati.

settings-ignored-servers-option-remove = Rimuovi
# Data

settings-menu-data-category = Dati
settings-menu-clear-button = Svuota
settings-menu-clear-confirm-yes = Elimina
settings-menu-clear-engines-option = Motori scaricati
settings-menu-clear-engines-option-description = Elimina tutte le versioni del motore e i moduli scaricati. Verranno scaricati di nuovo al prossimo accesso a un server.
settings-menu-clear-engines-confirm-title = Eliminare i motori scaricati?
settings-menu-clear-engines-confirm-text = Tutte le versioni del motore e i moduli scaricati verranno eliminati. L'accesso a un server richiederà più tempo mentre il motore viene riscaricato. L'operazione non può essere annullata.
settings-menu-clear-engines-success = Motori scaricati eliminati.
settings-menu-clear-content-option = Contenuti di gioco
settings-menu-clear-content-option-description = Elimina tutti i contenuti dei server scaricati. Verranno scaricati di nuovo al prossimo accesso a un server.
settings-menu-clear-content-confirm-title = Eliminare i contenuti di gioco?
settings-menu-clear-content-confirm-text = Tutti i contenuti scaricati di ogni server verranno eliminati. L'accesso a un server richiederà più tempo mentre i contenuti vengono riscaricati. L'operazione non può essere annullata.
settings-menu-clear-content-success = Contenuti di gioco eliminati.
settings-menu-clear-busy = Attendi la fine del download in corso e riprova.
settings-menu-clear-client-running = Chiudi il gioco in esecuzione e riprova.
settings-menu-clear-failed = Impossibile eliminare i dati. Consulta i log del launcher per i dettagli.

settings-menu-development-client-category = Client di gioco
settings-menu-development-tracy-option = Profiler Tracy
settings-menu-development-tracy-option-description = Avvia il gioco con il profiler Tracy abilitato (prof.tracy.enabled). Serve il profiler versione 0.13.1, altre versioni non si collegano. Riduce leggermente le prestazioni.
settings-menu-development-tracy-localhost-option = Tracy: solo localhost
settings-menu-development-tracy-localhost-option-description = Accetta connessioni Tracy solo da questo computer. Se disabilitato, Tracy ascolta su tutte le interfacce di rete.
settings-menu-development-tracy-launch-option = Tracy: apri il profiler automaticamente
settings-menu-development-tracy-launch-option-description = Scarica Tracy 0.13.1 al primo avvio e aprilo già collegato al gioco. Solo Windows, su Linux compila il profiler da solo.
settings-menu-development-crash-dumps-option = Dump dei crash
settings-menu-development-crash-dumps-option-description = Scrive un dump della memoria quando il gioco va in crash, anche per crash nativi (access violation / SIGSEGV). Aprilo con dotnet-dump analyze, WinDbg o Visual Studio. Un dump può superare un gigabyte. Su Linux e macOS accanto viene scritto un .crashreport.json leggibile con gli stack di tutti i thread.
settings-menu-development-crash-dumps-retain-option = Dump da conservare
settings-menu-development-crash-dumps-retain-option-description = I dump più vecchi vengono eliminati prima di ogni avvio.
settings-menu-development-crash-dumps-folder-option = Cartella dei dump
settings-menu-development-crash-dumps-folder-option-description = Anche il log del client indica il dump scritto per un crash.
settings-menu-development-crash-dumps-folder-button = Apri
settings-menu-development-cvars-option = Override CVar del client
settings-menu-development-cvars-option-description = CVar aggiuntive passate al client all'avvio. Le CVar replicate dal server vengono comunque sovrascritte dal server.
settings-menu-development-cvars-option-helper = Una coppia key=value per riga o separate da ";", le righe che iniziano con # vengono ignorate

# Audio

settings-menu-audio-category = Audio
settings-menu-audio-output-mode-option = Configurazione altoparlanti
settings-menu-audio-output-mode-option-description = Per quale configurazione di altoparlanti il gioco elabora l'audio. Se mancano voci o alcuni suoni, prova "Stereo" o "Cuffie". Richiede il motore Starlight.
settings-menu-audio-output-mode-auto = Automatico
settings-menu-audio-output-mode-stereo = Stereo
settings-menu-audio-output-mode-headphones = Cuffie (HRTF)
settings-menu-audio-output-mode-quad = Quadrifonico
settings-menu-audio-output-mode-surround51 = Surround 5.1
settings-menu-audio-output-mode-surround71 = Surround 7.1
settings-menu-audio-output-mode-mono = Mono
settings-menu-audio-follow-device-option = Segui il dispositivo di uscita di sistema
settings-menu-audio-follow-device-option-description = Cambia l'uscita audio del gioco quando cambia il dispositivo predefinito di sistema, ad esempio collegando le cuffie. Richiede il motore Starlight.
settings-menu-export-option = Esporta dati
settings-menu-export-option-description = Salva in un file impostazioni, server preferiti e note. Account, token, password del proxy e percorsi delle cartelle non sono inclusi. Le note vengono salvate così come sono.
settings-menu-export-button = Esporta
settings-menu-export-file-type = Dati del launcher
settings-menu-export-success = Dati salvati in { $path }
settings-menu-export-failed = Impossibile salvare i dati, vedi il log del launcher.
settings-menu-import-option = Importa dati
settings-menu-import-option-description = Carica impostazioni, server preferiti e note da un file esportato.
settings-menu-import-button = Importa
settings-menu-import-success = Impostazioni importate. Preferiti aggiunti: { $favorites }, note importate: { $notes }.
settings-menu-import-proxy-password = La password del proxy non è salvata nel file, inseriscila di nuovo nelle impostazioni di rete.
settings-menu-import-invalid = Questo non è un file di dati del launcher oppure è danneggiato. Non è stato modificato nulla.
settings-menu-import-newer = Il file è stato creato da una versione più recente del launcher. Aggiorna il launcher e riprova.
settings-menu-import-failed = Impossibile importare i dati, vedi il log del launcher.
import-trust-dialog-cdn-title = Fidarsi delle nuove chiavi CDN?
import-trust-dialog-cdn-body = Questo file aggiunge CDN con chiavi pubbliche che il launcher non conosce. Il proprietario di una chiave del genere può eseguire il proprio codice sul tuo computer. Fidati solo se hai ricevuto le chiavi direttamente dal proprietario del CDN. Senza di esse verrà importato tutto il resto e la tua lista CDN attuale resterà invariata.
import-trust-dialog-trust = Fidati e importa
import-trust-dialog-cdn-skip = Importa senza CDN
import-trust-dialog-source-title = Fidarsi delle nuove fonti del server locale?
import-trust-dialog-source-body = Questo file aggiunge fonti di build del server locale che il launcher non conosce. Queste build non sono firmate e girano senza sandbox, quindi il proprietario di una fonte del genere può eseguire il proprio codice sul tuo computer quando avvii il server. Fidati solo delle fonti che conosci. Senza di esse verrà importato tutto il resto e la tua lista di fonti attuale resterà invariata.
import-trust-dialog-source-skip = Importa senza fonti
settings-menu-diagnostics-bundle-option = Raccogli diagnostica
settings-menu-diagnostics-bundle-option-description = Raccoglie in un unico zip per gli sviluppatori i log recenti di gioco e launcher, i report dei crash e le informazioni su sistema e GPU. I log contengono il tuo nome utente e i server a cui ti sei collegato.
settings-menu-diagnostics-bundle-button = Raccogli
settings-menu-diagnostics-bundle-success = Diagnostica salvata in { $path }
settings-menu-diagnostics-bundle-failed = Impossibile raccogliere la diagnostica, vedi il log del launcher.
client-diagnostics-title = Gioco in esecuzione
client-diagnostics-running = PID del client { $pid }. Contatori del runtime .NET in tempo reale, come dotnet-counters.
client-diagnostics-not-running = Il gioco non è in esecuzione.
client-diagnostics-dump-button = Crea dump
client-diagnostics-dump-hint = Mentre il dump viene scritto il gioco si blocca per qualche secondo. Serve per blocchi e problemi di memoria; i crash li cattura l'opzione dei dump dei crash.
client-diagnostics-dump-success = Dump salvato in { $path }
client-diagnostics-dump-failed = Impossibile creare il dump, vedi il log del launcher.
client-diagnostics-cpu = Uso CPU
client-diagnostics-working-set = Working set
client-diagnostics-gc-heap = Dimensione heap GC
client-diagnostics-alloc-rate = Velocità di allocazione
client-diagnostics-time-in-gc = Tempo nel GC
client-diagnostics-gen0 = Raccolte Gen 0
client-diagnostics-gen1 = Raccolte Gen 1
client-diagnostics-gen2 = Raccolte Gen 2
client-diagnostics-threadpool-queue = Coda del thread pool
client-diagnostics-threadpool-threads = Thread del thread pool
client-diagnostics-lock-contention = Contese sui lock
client-diagnostics-exceptions = Eccezioni

# Network

settings-menu-network-category = Rete
settings-menu-proxy-option = Proxy
settings-menu-proxy-option-description = Usato per l'elenco dei server, l'accesso e i download. Un proxy personalizzato viene passato anche al gioco e al server locale per le loro richieste web. La connessione di gioco è sempre diretta, come gli indirizzi della rete locale. Il ping non viene misurato per i server raggiunti tramite proxy.
settings-menu-proxy-mode-system = Di sistema
settings-menu-proxy-mode-none = Nessun proxy
settings-menu-proxy-mode-custom = Personalizzato
settings-menu-proxy-address = Indirizzo
settings-menu-proxy-address-helper = Ad esempio socks5://127.0.0.1:1080. Supportati: http, https, socks4, socks4a, socks5.
settings-menu-proxy-address-invalid = Inserisci un indirizzo con la porta, ad esempio socks5://127.0.0.1:1080
settings-menu-proxy-username = Nome utente (facoltativo)
settings-menu-proxy-password = Password (facoltativa)
settings-menu-proxy-save = Salva e usa
settings-menu-proxy-saved = Proxy salvato
settings-menu-proxy-save-failed = Impossibile cifrare la password del proxy, non è stato salvato nulla

# Content

settings-menu-content-category = Contenuti
settings-menu-downloads-category = Download
settings-menu-download-speed-limit-option = Limite velocità di download (KB/s)
settings-menu-download-speed-limit-option-description = Limita la velocità con cui vengono scaricati contenuti dei server, motori e moduli, così il launcher non occupa tutta la connessione. 0 significa nessun limite.
settings-menu-preload-favorites-option = Precarica server preferiti
settings-menu-preload-favorites-option-description = Mentre il launcher è inattivo, scarica in background gli aggiornamenti dei server preferiti, così la connessione è immediata. Vengono precaricati solo i server di cui hai accettato l'informativa sulla privacy.
settings-menu-preload-schedule-option = Precaricamento programmato
settings-menu-preload-schedule-option-description = Precarica solo nelle ore scelte (ora locale). Se la fine precede l'inizio, la fascia dura fino al giorno successivo. Un download incompleto riprende la volta successiva.
settings-menu-preload-schedule-start = Inizio del precaricamento programmato
settings-menu-preload-schedule-end = Fine del precaricamento programmato
settings-time-range-from = Dalle
settings-time-range-to = Alle
settings-time-range-invalid = Inserisci un orario, ad esempio 23:30
settings-menu-preload-speed-limit-option = Limite di velocità del precaricamento (KB/s)
settings-menu-preload-speed-limit-option-description = Limita solo il precaricamento in background. Il limite generale di velocità resta valido. 0 significa nessun limite separato.
settings-menu-preload-metered-option = Pausa su connessione a consumo
settings-menu-preload-metered-option-description = Non precarica finché il sistema segnala la connessione come a consumo, ad esempio dati mobili o hotspot del telefono.
settings-menu-storage-category = Spazio
settings-storage-option = Spazio occupato
settings-storage-option-description = Quanto spazio occupano i contenuti scaricati per ogni fork, ogni versione del motore e ogni modulo.
settings-storage-refresh = Aggiorna
settings-storage-content-section = Contenuti dei server · { $size }
settings-storage-content-empty = Nessun contenuto dei server scaricato.
settings-storage-unknown-fork = Fork sconosciuto
settings-storage-fork-versions = Versioni: { $count }
settings-storage-shared-note = I file condivisi tra più fork vengono contati per ognuno, quindi la somma può superare la dimensione del database.
settings-storage-engines-section = Motori e moduli · { $size }
settings-storage-engines-empty = Nessun motore scaricato.
settings-storage-engine = Motore
settings-menu-verify-content-option = Verifica e ripara contenuti
settings-menu-verify-content-option-description = Controlla ogni file scaricato con il suo hash e rimuove quelli danneggiati. Le versioni dei server che li usavano verranno riscaricate al prossimo accesso. Può richiedere qualche minuto.
settings-menu-verify-content-button = Verifica
settings-menu-verify-content-ok = Nessun problema trovato, file controllati: { $count }.
settings-menu-verify-content-repaired = Riparato: file danneggiati rimossi: { $corrupt }, versioni dei server da riscaricare: { $versions }, voci superflue rimosse: { $orphans }.
settings-menu-verify-content-rebuilt = Il database dei contenuti era danneggiato ed è stato ricreato. I contenuti dei server verranno riscaricati al prossimo accesso.
settings-menu-verify-content-failed = Impossibile verificare i contenuti. Vedi i log del launcher per i dettagli.
settings-menu-verify-content-cancelled = Verifica dei contenuti annullata.

settings-menu-verify-engines-option = Verifica e ripara motori
settings-menu-verify-engines-option-description = Controlla i motori e i moduli scaricati con i loro hash e rimuove quelli danneggiati. Verranno riscaricati al prossimo accesso. I moduli installati da versioni precedenti del launcher non possono essere verificati, quindi vengono lasciati invariati.
settings-menu-verify-engines-button = Verifica
settings-menu-verify-engines-ok = Nessun problema trovato. Motori controllati: { $engines }, moduli: { $modules }.
settings-menu-verify-engines-repaired = Riparato. Da riscaricare al prossimo accesso: motori - { $engines }, moduli - { $modules }. Elementi superflui rimossi: { $leftovers }.
settings-menu-verify-engines-unverified = Moduli senza hash, lasciati senza verifica: { $modules }.
settings-menu-verify-engines-failed = Impossibile verificare i motori. Vedi i log del launcher per i dettagli.
settings-menu-verify-engines-cancelled = Verifica dei motori annullata.

settings-menu-compact-content-option = Compatta database
settings-menu-compact-content-option-description = Restituisce al disco lo spazio lasciato nel database dei contenuti dai file eliminati. I contenuti scaricati vengono conservati. Spazio che verrà liberato: { $size }.
settings-menu-compact-content-option-description-measuring = Calcolo dello spazio liberabile...
settings-menu-compact-content-option-description-empty = Il database dei contenuti non ha spazio inutilizzato, niente da compattare.
settings-menu-compact-content-button = Compatta
settings-menu-compact-content-success = Database compattato, spazio liberato: { $size }.
settings-menu-compact-content-no-space = Spazio su disco insufficiente per compattare il database, servono { $size }.
settings-menu-compact-content-cancelled = Compattazione del database annullata.
settings-menu-compact-content-failed = Impossibile compattare il database. Vedi i log del launcher per i dettagli.
