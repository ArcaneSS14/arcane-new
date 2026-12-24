server-ban-webhook-title = Серверный бан
role-ban-webhook-title = Бан роли

ban-webhook-footer = Сервер: { $serverName }, раунд: { $roundId }
server-ban-webhook-name = BanHammer Arcane
ban-webhook-empty = Нет.
ban-webhook-empty-expiration = `Бессрочно.`
server-ban-webhook-description =
    > **Нарушитель:** `{ $player }`
    > **Модератор:** `{ $admin }`

    > **Истекает:** { $expiration }

    > **Степень тяжести:** `{ $severity }`
    > **Причина:** `{ $reason }`
role-ban-webhook-description =
    > **Нарушитель:** `{ $player }`
    > **Модератор:** `{ $admin }`

    > **Истекает:** { $expiration }

    > **Степень тяжести:** `{ $severity }`
    > **Причина:** `{ $reason }`

    > **Роли:**
    { $roles }

dclass-ban-webhook-title = Только D-класс
dclass-ban-webhook-description = { server-ban-webhook-description }
pacifism-ban-webhook-title = Пацифизм
pacifism-ban-webhook-description = { server-ban-webhook-description }
hard-pacifism-ban-webhook-title = Жёсткий пацифизм
hard-pacifism-ban-webhook-description = { server-ban-webhook-description }
ban-webhook-redacted = [Скрыто]
unknown-ban-webhook-title = Ограничение
