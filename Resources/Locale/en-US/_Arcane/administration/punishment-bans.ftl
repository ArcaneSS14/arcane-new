ban-panel-dclass = D-class restriction
ban-panel-pacifism = Pacifism
ban-panel-hard-pacifism = Hard pacifism
ban-list-type-dclass = D-class
ban-list-type-pacifism = Pacifism
ban-list-type-hard-pacifism = Hard pacifism
admin-notes-type-dclass-ban = D-class restriction
admin-notes-type-pacifism-ban = Pacifism restriction
admin-notes-type-hard-pacifism-ban = Hard-pacifism restriction
admin-note-editor-type-dclass-ban = D-class restriction
admin-note-editor-type-pacifism-ban = Pacifism restriction
admin-note-editor-type-hard-pacifism-ban = Hard-pacifism restriction

cmd-dclassban-desc = Restricts a player to D-class roles and enforces hard pacifism.
cmd-dclassban-help = Usage: dclassban <username/uid> <reason> [durationMinutes=0] [severity] [webhookReason]
cmd-dclassban-success = D-class restriction #{ $id } applied to { $target }.
cmd-dclassban-hint = Player name or user ID
cmd-dclassban-hint-reason = Reason
cmd-dclassban-hint-duration = Duration in minutes (0 for permanent)
cmd-dclassban-hint-severity = Severity

cmd-pacifyban-desc = Enforces ordinary pacifism on a player.
cmd-pacifyban-help = Usage: pacifyban <username/uid> <reason> [durationMinutes=0] [severity] [webhookReason]
cmd-pacifyban-success = Pacifism #{ $id } applied to { $target }.
cmd-pacifyban-hint = Player name or user ID
cmd-pacifyban-hint-reason = Reason
cmd-pacifyban-hint-duration = Duration in minutes (0 for permanent)
cmd-pacifyban-hint-severity = Severity

cmd-hardpacifyban-desc = Enforces hard pacifism and restricts combat, chemistry and antagonist roles.
cmd-hardpacifyban-help = Usage: hardpacifyban <username/uid> <reason> [durationMinutes=0] [severity] [webhookReason]
cmd-hardpacifyban-success = Hard pacifism #{ $id } applied to { $target }.
cmd-hardpacifyban-hint = Player name or user ID
cmd-hardpacifyban-hint-reason = Reason
cmd-hardpacifyban-hint-duration = Duration in minutes (0 for permanent)
cmd-hardpacifyban-hint-severity = Severity

punishment-ban-dclass-active = You are restricted to D-class roles and hard pacifism. Reason: { $reason }. Expires: { $expires }.
punishment-ban-pacifism-active = Pacifism is enforced on your character. Reason: { $reason }. Expires: { $expires }.
punishment-ban-hard-pacifism-active = Hard pacifism is enforced on your character. Reason: { $reason }. Expires: { $expires }.
punishment-ban-pardoned = Your restriction has been lifted: { $type }.
punishment-ban-admin-alert = { $admin } applied { $type } (#{ $id }) to { $target }. Reason: { $reason }. Expires: { $expires }.
role-ban-dclass-only = You can only play D-class until your restriction ends.
role-ban-dclass-restricted-only = The D-class role is unavailable.
punishment-restriction-blocked-action = Your restrictions do not allow this action.

ban-panel-private-reason-title = Reason (player and admin notes)
ban-panel-public-reason-title = Public Discord reason (optional)
ban-panel-webhook-reason-placeholder = Leave blank to use the reason above.
ban-panel-dclass-hint = Only D-class roles are available. Hard pacifism applies to your character.
ban-panel-pacifism-hint = Prevents attacks. Ordinary interactions remain available.
ban-panel-hard-pacifism-hint = Blocks weapons, dangerous chemicals, combat and antagonist roles.
ban-panel-preset-hour = 1h
ban-panel-preset-day = 1d
ban-panel-preset-three-days = 3d
ban-panel-preset-week = 7d
ban-panel-preset-month = 30d
ban-panel-preset-permanent = Forever
ban-panel-apply-restriction = Apply restriction
ban-panel-submitting = Submitting…
ban-panel-invalid-duration = Invalid duration. Use whole minutes.
ban-panel-invalid-selection = Check the selected type, severity, roles and reason.
ban-panel-restrictions-loading = Loading restrictions…
ban-panel-restrictions-refresh-failed = The restrictions list could not be refreshed. Reopen the panel to try again.
punishment-command-failed = Could not confirm the change. Check the ban history and server logs before trying again.
admin-notes-ban-duration-prefix = for
ban-panel-confirm-type = Confirm: { $type }?
ban-panel-punishments-tab = Restrictions
ban-panel-punishments-tab-count = Restrictions ({ $count })
ban-panel-active-summary = Active restrictions: { $restrictions }
ban-panel-active-punishment =
    { $type } (#{ $id })
    Issued: { $issued }. Expires: { $expires }.
    Moderator: { $admin }
    Reason: { $reason }
ban-panel-no-active-punishments = No active restrictions.
ban-panel-unknown-type = Unknown restriction
ban-panel-pardon = Remove
ban-panel-pardon-confirm = Remove #{ $id }?
ban-list-punishment-bans = Restrictions (account history)
player-panel-active-punishments = Active restrictions: { $count }
cmd-punishment-ban-hint-webhook-reason = Public Discord reason (optional)
punishment-ban-no-dclass-slots = No D-class slots are available. You may observe until a slot opens.
punishment-ban-expired = Your restriction { $type } (#{ $id }) has expired.
admin-notes-unknown-ban = [Unknown ban type { $type }] { $reason }
