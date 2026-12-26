ban-panel-dclass = Только D-класс
ban-panel-pacifism = Пацифизм
ban-panel-hard-pacifism = Жёсткий пацифизм
ban-list-type-dclass = Только D-класс
ban-list-type-pacifism = Пацифизм
ban-list-type-hard-pacifism = Жёсткий пацифизм
admin-notes-type-dclass-ban = Только D-класс
admin-notes-type-pacifism-ban = Пацифизм
admin-notes-type-hard-pacifism-ban = Жёсткий пацифизм
admin-note-editor-type-dclass-ban = Только D-класс
admin-note-editor-type-pacifism-ban = Пацифизм
admin-note-editor-type-hard-pacifism-ban = Жёсткий пацифизм

cmd-dclassban-desc = Оставляет игроку только роль D-класса и накладывает жёсткий пацифизм.
cmd-dclassban-help = Использование: dclassban <имя или ID> <причина> [срок в минутах; 0 — бессрочно] [тяжесть] [публичная причина]
cmd-dclassban-success = На { $target } наложено ограничение «Только D-класс» #{ $id }.
cmd-dclassban-hint = <имя или ID>
cmd-dclassban-hint-reason = <причина>
cmd-dclassban-hint-duration = [срок в минутах; 0 — бессрочно]
cmd-dclassban-hint-severity = [тяжесть]

cmd-pacifyban-desc = Накладывает на игрока обычный пацифизм.
cmd-pacifyban-help = Использование: pacifyban <имя или ID> <причина> [срок в минутах; 0 — бессрочно] [тяжесть] [публичная причина]
cmd-pacifyban-success = На { $target } наложен пацифизм #{ $id }.
cmd-pacifyban-hint = <имя или ID>
cmd-pacifyban-hint-reason = <причина>
cmd-pacifyban-hint-duration = [срок в минутах; 0 — бессрочно]
cmd-pacifyban-hint-severity = [тяжесть]

cmd-hardpacifyban-desc = Накладывает жёсткий пацифизм и закрывает СБ, химика, ГВ и роли антагонистов.
cmd-hardpacifyban-help = Использование: hardpacifyban <имя или ID> <причина> [срок в минутах; 0 — бессрочно] [тяжесть] [публичная причина]
cmd-hardpacifyban-success = На { $target } наложен жёсткий пацифизм #{ $id }.
cmd-hardpacifyban-hint = <имя или ID>
cmd-hardpacifyban-hint-reason = <причина>
cmd-hardpacifyban-hint-duration = [срок в минутах; 0 — бессрочно]
cmd-hardpacifyban-hint-severity = [тяжесть]

punishment-ban-dclass-active = Вам доступна только роль D-класса, на персонажа действует жёсткий пацифизм. Причина: { $reason }. Истекает: { $expires }.
punishment-ban-pacifism-active = На вашего персонажа наложен пацифизм. Причина: { $reason }. Истекает: { $expires }.
punishment-ban-hard-pacifism-active = На вашего персонажа наложен жёсткий пацифизм. Причина: { $reason }. Истекает: { $expires }.
punishment-ban-pardoned = С вас снято ограничение: { $type }.
punishment-ban-admin-alert = { $admin } применил ограничение «{ $type }» (#{ $id }) к { $target }. Причина: { $reason }. Истекает: { $expires }.
punishment-ban-expires-permanent = бессрочно
punishment-ban-target-ip-hwid = игроку по IP/HWID
role-ban-dclass-only = Пока действует ограничение, вам доступна только роль D-класса.
role-ban-dclass-restricted-only = Роль D-класса доступна только игрокам с ограничением «Только D-класс».
punishment-restriction-blocked-action = Ваши ограничения не позволяют выполнить это действие.

ban-panel-private-reason-title = Причина (игроку и в заметки)
ban-panel-public-reason-title = Публичная причина для Discord (необязательно)
ban-panel-webhook-reason-placeholder = Оставьте пустым, чтобы использовать причину выше.
ban-panel-dclass-hint = Игроку доступна только роль D-класса, на персонажа действует жёсткий пацифизм.
ban-panel-pacifism-hint = Запрещает атаковать и причинять вред. Обычные взаимодействия и роли доступны.
ban-panel-hard-pacifism-hint = Запрещает оружие, опасные предметы и химию, СБ, химика, ГВ и роли антагонистов.
ban-panel-preset-hour = 1ч
ban-panel-preset-day = 1д
ban-panel-preset-three-days = 3д
ban-panel-preset-week = 7д
ban-panel-preset-month = 30д
ban-panel-preset-permanent = Навсегда
ban-panel-apply-restriction = Применить ограничение
ban-panel-submitting = Отправка…
ban-panel-invalid-duration = Некорректный срок (целые минуты)
ban-panel-invalid-selection = Проверьте тип бана, тяжесть, роли и причину.
ban-panel-restrictions-loading = Загрузка ограничений…
ban-panel-restrictions-refresh-failed = Не удалось обновить список ограничений. Откройте панель заново, чтобы повторить попытку.
punishment-command-failed = Не удалось выполнить действие. Перед повтором проверьте список банов и логи сервера.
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
ban-list-punishment-bans = Ограничения
player-panel-active-punishments = Активные ограничения: { $count }
cmd-punishment-ban-hint-webhook-reason = [публичная причина]
punishment-ban-no-dclass-slots = Свободных слотов D-класса нет. Вы можете остаться в наблюдателях, пока не освободится слот.
punishment-ban-expired = Истёк срок ограничения «{ $type }» (#{ $id }).
admin-notes-unknown-ban = [Неизвестный тип бана { $type }] { $reason }
