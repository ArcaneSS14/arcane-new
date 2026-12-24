ban-panel-dclass = Ограничение D-класса
ban-panel-pacifism = Пацификация
ban-panel-hard-pacifism = Жёсткая пацификация
ban-list-type-dclass = D-класс
ban-list-type-pacifism = Пацификация
ban-list-type-hard-pacifism = Жёсткая пацификация
admin-notes-type-dclass-ban = Ограничение D-класса
admin-notes-type-pacifism-ban = Пацификация
admin-notes-type-hard-pacifism-ban = Жёсткая пацификация
admin-note-editor-type-dclass-ban = Ограничение D-класса
admin-note-editor-type-pacifism-ban = Пацификация
admin-note-editor-type-hard-pacifism-ban = Жёсткая пацификация

cmd-dclassban-desc = Ограничивает игрока ролями D-класса и накладывает жёсткую пацификацию.
cmd-dclassban-help = Использование: dclassban <имя/uid> <причина> [длительностьВМинутах=0] [тяжесть] [публичнаяПричина]
cmd-dclassban-success = На { $target } наложено ограничение D-класса #{ $id }.
cmd-dclassban-hint = Имя игрока или идентификатор пользователя
cmd-dclassban-hint-reason = Причина
cmd-dclassban-hint-duration = Длительность в минутах (0 — бессрочно)
cmd-dclassban-hint-severity = Степень тяжести

cmd-pacifyban-desc = Накладывает на игрока обычную пацификацию.
cmd-pacifyban-help = Использование: pacifyban <имя/uid> <причина> [длительностьВМинутах=0] [тяжесть] [публичнаяПричина]
cmd-pacifyban-success = На { $target } наложена пацификация #{ $id }.
cmd-pacifyban-hint = Имя игрока или идентификатор пользователя
cmd-pacifyban-hint-reason = Причина
cmd-pacifyban-hint-duration = Длительность в минутах (0 — бессрочно)
cmd-pacifyban-hint-severity = Степень тяжести

cmd-hardpacifyban-desc = Накладывает жёсткую пацификацию и запрещает боевые, химические и антагонистические роли.
cmd-hardpacifyban-help = Использование: hardpacifyban <имя/uid> <причина> [длительностьВМинутах=0] [тяжесть] [публичнаяПричина]
cmd-hardpacifyban-success = На { $target } наложена жёсткая пацификация #{ $id }.
cmd-hardpacifyban-hint = Имя игрока или идентификатор пользователя
cmd-hardpacifyban-hint-reason = Причина
cmd-hardpacifyban-hint-duration = Длительность в минутах (0 — бессрочно)
cmd-hardpacifyban-hint-severity = Степень тяжести

punishment-ban-dclass-active = Вам доступны только роли D-класса; действует жёсткая пацификация. Причина: { $reason }. Ограничение истекает: { $expires }.
punishment-ban-pacifism-active = На вашего персонажа наложена пацификация. Причина: { $reason }. Ограничение истекает: { $expires }.
punishment-ban-hard-pacifism-active = На вашего персонажа наложена жёсткая пацификация. Причина: { $reason }. Ограничение истекает: { $expires }.
punishment-ban-pardoned = С вас снято ограничение: { $type }.
punishment-ban-admin-alert = { $admin } применил ограничение «{ $type }» (#{ $id }) к { $target }. Причина: { $reason }. Срок: { $expires }.
role-ban-dclass-only = Вам доступна только роль D-класса до окончания ограничения.
role-ban-dclass-restricted-only = Роль D-класса недоступна.
punishment-restriction-blocked-action = Ваши ограничения не позволяют выполнить это действие.

ban-panel-private-reason-title = Причина (игроку и в заметки)
ban-panel-public-reason-title = Публичная причина для Discord (необязательно)
ban-panel-webhook-reason-placeholder = Оставьте пустым, чтобы использовать причину выше.
ban-panel-dclass-hint = Доступны только роли D-класса. На персонажа действует жёсткая пацификация.
ban-panel-pacifism-hint = Запрещает атаки. Обычные взаимодействия доступны.
ban-panel-hard-pacifism-hint = Запрещает оружие, опасные химикаты, боевые и антагонистические роли.
ban-panel-preset-hour = 1ч
ban-panel-preset-day = 1д
ban-panel-preset-three-days = 3д
ban-panel-preset-week = 7д
ban-panel-preset-month = 30д
ban-panel-preset-permanent = Навсегда
ban-panel-apply-restriction = Применить ограничение
ban-panel-submitting = Отправка…
ban-panel-invalid-duration = Нужен допустимый срок в целых минутах.
ban-panel-invalid-selection = Проверьте тип, тяжесть, роли и причину ограничения.
ban-panel-restrictions-loading = Загрузка ограничений…
ban-panel-restrictions-refresh-failed = Не удалось обновить список ограничений. Откройте панель заново, чтобы повторить попытку.
punishment-command-failed = Не удалось подтвердить изменение. Перед повторной попыткой проверьте историю банов и журнал сервера.
admin-notes-ban-duration-prefix = на
ban-panel-confirm-type = Подтвердить: { $type }?
ban-panel-punishments-tab = Ограничения
ban-panel-punishments-tab-count = Ограничения ({ $count })
ban-panel-active-summary = Активные ограничения: { $restrictions }
ban-panel-active-punishment =
    { $type } (#{ $id })
    Выдано: { $issued }. Истекает: { $expires }.
    Модератор: { $admin }
    Причина: { $reason }
ban-panel-no-active-punishments = Активных ограничений нет.
ban-panel-unknown-type = Неизвестное ограничение
ban-panel-pardon = Снять
ban-panel-pardon-confirm = Снять #{ $id }?
ban-list-punishment-bans = Ограничения (история аккаунта)
player-panel-active-punishments = Активные ограничения: { $count }
cmd-punishment-ban-hint-webhook-reason = Публичная причина для Discord (необязательно)
punishment-ban-no-dclass-slots = Свободных мест D-класса нет. Вы можете наблюдать до появления места.
punishment-ban-expired = Истёк срок ограничения «{ $type }» (#{ $id }).
admin-notes-unknown-ban = [Неизвестный тип бана { $type }] { $reason }
