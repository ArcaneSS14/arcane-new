ban-webhook-footer = Server: { $serverName }, round: { $roundId }
server-ban-webhook-name = BanHammer Arcane
server-ban-webhook-title = Server ban
role-ban-webhook-title = Role ban

ban-webhook-empty = None.
ban-webhook-empty-expiration = `Never.`

server-ban-webhook-description =
    > **Offender:** `{ $player }`
    > **Moderator:** `{ $admin }`

    > **Expires:** { $expiration }

    > **Severity:** `{ $severity }`
    > **Reason:** `{ $reason }`

role-ban-webhook-description =
    > **Offender:** `{ $player }`
    > **Moderator:** `{ $admin }`

    > **Expires:** { $expiration }

    > **Severity:** `{ $severity }`
    > **Reason:** `{ $reason }`

    > **Roles:**
    { $roles }

dclass-ban-webhook-title = D-class only
dclass-ban-webhook-description = { server-ban-webhook-description }
pacifism-ban-webhook-title = Pacifism
pacifism-ban-webhook-description = { server-ban-webhook-description }
hard-pacifism-ban-webhook-title = Hard pacifism
hard-pacifism-ban-webhook-description = { server-ban-webhook-description }
ban-webhook-redacted = [Redacted]
unknown-ban-webhook-title = Ban restriction
