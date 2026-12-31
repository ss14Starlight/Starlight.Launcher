# Errors/Warnings

auth-menu-token-verify-warning = Не удалось проверить токен: { $ex }
auth-menu-token-verify-offline = Сервер авторизации недоступен. Используем сохранённую сессию.
auth-menu-session-expired-warning = Срок действия вашей сессии истек. Пожалуйста, войдите заново.
auth-menu-discord-login-error = Вход в Discord отменен или срок его действия истек.
auth-menu-discord-connect-fail = Не удалось подключиться к Discord.
auth-menu-enter-info-error = Введите свое имя пользователя и пароль.
auth-menu-incorrect-info-error = Неверное имя пользователя или пароль.
auth-menu-unconfirmed-info-error = Ваша учетная запись не подтверждена. Проверьте свою электронную почту.
auth-menu-tfa-required-error = Введите код двухфакторной аутентификации.
auth-menu-account-blocked-error = Аккаунт заблокирован.
auth-menu-tfa-invalid-error = Неверный код двухфакторной аутентификации.
auth-menu-no-server-error = Не выбран сервер авторизации. Выберите его в настройках.
auth-menu-server-unreachable-error = Не удалось связаться с сервером авторизации. Проверьте подключение и попробуйте снова.
auth-menu-server-unknown-error = Сервер авторизации вернул неизвестную ошибку. Попробуйте позже.
auth-menu-server-invalid-response-error = Сервер авторизации прислал некорректный ответ. Попробуйте позже.
auth-menu-link-not-found-error = Аккаунт для привязки не найден.
auth-menu-link-verify-error = Не удалось подтвердить аккаунт SS14 на сервере Starlight.
auth-menu-link-refused-error = Сервер Starlight отклонил привязку (код { $status }).
auth-menu-link-partial-error = Привязана только часть входов: { $reason }
auth-menu-steam-login-error = Вход через Steam отменён или истёк.
auth-menu-steam-connect-fail = Не удалось подключиться к Steam.
auth-menu-oauth-not-selected-error = Вход выполнен, но выбрать аккаунт не удалось.
auth-menu-oauth-other-player-error = Этот аккаунт { $provider } привязан к другому игроку на сервере.
auth-menu-oauth-browser-error = Не удалось открыть браузер для входа.
auth-menu-oauth-link-required-error = Ваш аккаунт { $provider } не привязан к игроку. Привяжите его на сайте и попробуйте снова.
auth-menu-oauth-failed-error = Не удалось войти через { $provider }.
auth-menu-oauth-user-error = Не удалось получить данные аккаунта { $provider } (код { $status }). Попробуйте позже.
auth-menu-username-empty-error = Имя пользователя пустое.
auth-menu-username-unusable-error = В имени пользователя нет допустимых символов.
auth-menu-username-short-error = Имя пользователя слишком короткое. Минимальная длина: { $min }.
auth-menu-username-latin-error = В имени пользователя слишком мало латинских букв.
auth-menu-forgot-notvalid-email-error = Введите действительный адрес электронной почты.

auth-menu-register-username-missing = Введите свое имя пользователя
auth-menu-register-invalid-email = Введите действительный адрес электронной почты
auth-menu-register-too-short-pass = Пароль должен состоять как минимум из 8 символов
auth-menu-register-dont-match-pass = Пароли не совпадают

# Snackbars(not including errors/warnings)

auth-menu-account-deleted = Учетная запись { $account } удалена.
auth-menu-discord-linked-status = Discord привязан к { $account }.
auth-menu-discord-renewed = Сеанс в Discord возобновлен.
auth-menu-steam-renewed = Сеанс в Steam возобновлен.
auth-menu-attach-login-error = Вход через браузер не был завершён вовремя. Попробуйте снова и завершите его в течение 5 минут.
auth-menu-attach-connect-fail = Не удалось связаться с сервером авторизации Starlight. Проверьте подключение и попробуйте снова.
auth-menu-welcome-message = Добро пожаловать, { $username }!
auth-menu-email-resent = Письмо было отправлено повторно.
auth-menu-email-resent-info = Чтобы отправить письмо повторно, введите свой адрес электронной почты в поле "Имя пользователя".
auth-menu-register-success = Регистрация прошла успешно! Теперь вы можете войти.
auth-menu-register-required-confirmation = Регистрация прошла успешно! На адрес { $email } отправлено письмо для подтверждения вашей учетной записи.

# Statuses

auth-menu-online-status = Онлайн
auth-menu-expired-status = Сеанс истек
auth-menu-unsure-status = Проверка...
auth-menu-unreachable-status = Сервер авторизации недоступен
auth-menu-ss14-expired-status = Сеанс SS14 истек, войдите заново

# Account List

auth-menu-accounts-mode = Учетные записи
auth-menu-active-chip = Активный
auth-menu-no-accounts = Вы ещё не добавили ни одной учетной записи.
auth-menu-no-accounts-hint = Нажмите "Добавить аккаунт", чтобы войти или зарегистрироваться
auth-menu-discord-linked-tooltip = Discord привязан
auth-menu-login-again-button = Войти заново
auth-menu-ss14-relogin-button = Войти в SS14 заново
auth-menu-select-button = Выбрать
auth-menu-link-discord-button = Привязать Discord
auth-menu-add-account-button = Добавить аккаунт
auth-menu-delete-account-button = Удалить аккаунт

# SignIn

auth-menu-signin-login-again = Войти заново
auth-menu-signin-login = Войти
auth-menu-signin-status-busy = Вход...
auth-menu-signin-status-wait = Войти

# General Entries

auth-menu-username-label = Имя пользователя
auth-menu-email-label = Электронная почта
auth-menu-password-label = Пароль
auth-menu-confirm-label = Подтвердите пароль
auth-menu-2fa-label = Код двухфакторной аутентификации
auth-menu-resend-confirmation = Повторно отправить письмо с подтверждением
auth-menu-signin-method-discord = Войти через Discord
auth-menu-signin-forgot-password = Забыли пароль?
auth-menu-signin = Войти

# Registration

auth-menu-registration = Регистрация
auth-menu-registration-status-busy = Регистрация...
auth-menu-registration-status-wait = Зарегистрироваться

auth-menu-registration-disabled-title = Регистрация отключена
auth-menu-registration-disabled-hint =
    На данный момент официальный разработчик отклонил запрос на восстановление API регистрации.
    Пожалуйста, зарегистрируйтесь через Discord или на официальном сайте SS14.

auth-menu-registration-back-to-signin = Вернуться ко входу

# ForgotPassword

auth-menu-forgotpassword = Восстановление пароля
auth-menu-forgotpassword-alert = Если учетная запись с этим адресом электронной почты существует, на него были отправлены инструкции по сбросу пароля.
auth-menu-enter-email-label = Введите адрес электронной почты, привязанный к вашей учетной записи.
auth-menu-forgotpassword-status-busy = Отправляем...
auth-menu-forgotpassword-status-wait = Отправить

# Link

auth-menu-can-play-no-discord = Можно играть без Discord
auth-menu-link-account-button = Привязать аккаунт
auth-menu-needs-discord = Требуется авторизация через Discord
auth-menu-link-account-title = Привязка аккаунта
auth-menu-link-account-hint     = Войдите в аккаунт сервера авторизации, чтобы играть без Discord
auth-menu-link-account-confirm  = Привязать
auth-menu-link-account-busy     = Привязываем...
auth-menu-account-linked        = Аккаунт { $account } привязан

# NullLink profile

auth-menu-steam-linked-status = Steam привязан к { $account }.
auth-menu-steam-linked-tooltip = Steam привязан
auth-menu-signin-method-steam = Войти через Steam
auth-menu-link-steam-button = Привязать Steam
auth-profile-make-active = Играть с этого аккаунта
auth-profile-refresh = Обновить
auth-profile-user-id = ID аккаунта
auth-profile-total-playtime = Всего наиграно
auth-profile-servers-played = Серверов
auth-profile-achievements-count = Достижений
auth-profile-top-role = Любимая роль
auth-profile-duration-m = { $minutes } мин
auth-profile-duration-hm = { $hours } ч { $minutes } мин
auth-profile-playtime-title = Время на серверах
auth-profile-playtime-empty = NullLink пока не записал время игры для этого аккаунта.
auth-profile-server-offline = Сервер выключен или больше не в списке
auth-profile-more-roles = ещё { $count }
auth-profile-less-roles = Свернуть
auth-profile-achievements-title = Достижения
auth-profile-achievements-empty = Пока нет открытых достижений.
auth-profile-achievement-by = { $character } на { $server }
auth-profile-achievement-server = На { $server }
auth-profile-resources-title = Ресурсы
auth-profile-not-linked-title = Профиль NullLink недоступен
auth-profile-not-linked-hint = NullLink узнаёт игроков по сессии Starlight. Привяжите к аккаунту Discord или Steam, чтобы видеть время игры и достижения.
auth-profile-unauthorized-title = Сессия истекла
auth-profile-unauthorized-hint = Войдите заново, чтобы загрузить профиль NullLink.
auth-profile-unavailable-title = Не удалось загрузить профиль
auth-profile-unavailable-hint = NullLink сейчас недоступен. Попробуйте чуть позже.
auth-profile-retry = Повторить

# Сессии

auth-sessions-title = Активные сессии
auth-sessions-hint = Устройства, на которых выполнен вход через Discord или Steam. Входы по паролю SS14 на других устройствах не видны: сервер авторизации SS14 о них не сообщает.
auth-sessions-current = Этот лаунчер
auth-sessions-unknown-platform = Неизвестное устройство
auth-sessions-dates = Вход { $created }, обновлена { $renewed }
auth-sessions-renewed = Обновлена { $renewed }
auth-sessions-empty = Активных сессий нет.
auth-sessions-revoke = Завершить сессию
auth-sessions-revoke-current-confirm = Это сессия текущего лаунчера. Чтобы снова использовать её здесь, придётся войти заново.
auth-sessions-revoke-all = Выйти везде
auth-sessions-revoke-all-confirm = Все сессии Discord и Steam завершатся на всех устройствах, а аккаунт будет удалён из этого лаунчера вместе со входом SS14. Привязки Discord и Steam сохранятся. Входы по паролю SS14 на других устройствах останутся, чтобы завершить их, смените пароль.
auth-sessions-revoked = Сессия завершена.
auth-sessions-revoked-all = Выполнен выход на всех устройствах.
auth-sessions-error-unauthorized = Сессия истекла. Войдите заново, чтобы управлять сессиями.
auth-sessions-error-unavailable = Сервис сессий недоступен. Попробуйте чуть позже.
