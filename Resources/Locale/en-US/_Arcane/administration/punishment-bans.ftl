ban-panel-dclass = D-class only
ban-panel-pacifism = Pacifism
ban-panel-hard-pacifism = Hard pacifism
ban-list-type-dclass = D-class only
ban-list-type-pacifism = Pacifism
ban-list-type-hard-pacifism = Hard pacifism
admin-notes-type-dclass-ban = D-class only
admin-notes-type-pacifism-ban = Pacifism
admin-notes-type-hard-pacifism-ban = Hard pacifism
admin-note-editor-type-dclass-ban = D-class only
admin-note-editor-type-pacifism-ban = Pacifism
admin-note-editor-type-hard-pacifism-ban = Hard pacifism

cmd-dclassban-desc = Restricts a player to the D-class role and enforces hard pacifism.
cmd-dclassban-help = Usage: dclassban <name or user ID> <reason> [duration in minutes; 0 for permanent] [severity] [public reason]
cmd-dclassban-success = D-class only restriction #{ $id } applied to { $target }.
cmd-dclassban-hint = <name or user ID>
cmd-dclassban-hint-reason = <reason>
cmd-dclassban-hint-duration = [duration in minutes; 0 for permanent]
cmd-dclassban-hint-severity = [severity]

cmd-pacifyban-desc = Enforces ordinary pacifism on a player.
cmd-pacifyban-help = Usage: pacifyban <name or user ID> <reason> [duration in minutes; 0 for permanent] [severity] [public reason]
cmd-pacifyban-success = Pacifism #{ $id } applied to { $target }.
cmd-pacifyban-hint = <name or user ID>
cmd-pacifyban-hint-reason = <reason>
cmd-pacifyban-hint-duration = [duration in minutes; 0 for permanent]
cmd-pacifyban-hint-severity = [severity]

cmd-hardpacifyban-desc = Enforces hard pacifism and restricts Security, Chemist, CMO and antagonist roles.
cmd-hardpacifyban-help = Usage: hardpacifyban <name or user ID> <reason> [duration in minutes; 0 for permanent] [severity] [public reason]
cmd-hardpacifyban-success = Hard pacifism #{ $id } applied to { $target }.
cmd-hardpacifyban-hint = <name or user ID>
cmd-hardpacifyban-hint-reason = <reason>
cmd-hardpacifyban-hint-duration = [duration in minutes; 0 for permanent]
cmd-hardpacifyban-hint-severity = [severity]

punishment-ban-dclass-active = Only the D-class role is available to you, and hard pacifism applies to your character. Reason: { $reason }. Expires: { $expires }.
punishment-ban-pacifism-active = Pacifism is enforced on your character. Reason: { $reason }. Expires: { $expires }.
punishment-ban-hard-pacifism-active = Hard pacifism is enforced on your character. Reason: { $reason }. Expires: { $expires }.
punishment-ban-pardoned = Your restriction has been lifted: { $type }.
punishment-ban-admin-alert = { $admin } applied the restriction “{ $type }” (#{ $id }) to { $target }. Reason: { $reason }. Expires: { $expires }.
punishment-ban-expires-permanent = permanent
punishment-ban-target-ip-hwid = the player identified by IP/HWID
role-ban-dclass-only = Only the D-class role is available until your restriction ends.
role-ban-dclass-restricted-only = The D-class role is only available to players with a D-class-only restriction.
punishment-restriction-blocked-action = Your restrictions do not allow this action.

ban-panel-private-reason-title = Reason (player and admin notes)
ban-panel-public-reason-title = Public Discord reason (optional)
ban-panel-webhook-reason-placeholder = Leave blank to use the reason above.
ban-panel-dclass-hint = Only the D-class role is available. Hard pacifism applies to the player's character.
ban-panel-pacifism-hint = Prevents attacks and harming others. Ordinary interactions and roles remain available.
ban-panel-hard-pacifism-hint = Blocks weapons, dangerous items and chemicals, Security, Chemist, CMO and antagonist roles.
ban-panel-preset-hour = 1h
ban-panel-preset-day = 1d
ban-panel-preset-three-days = 3d
ban-panel-preset-week = 7d
ban-panel-preset-month = 30d
ban-panel-preset-permanent = Forever
ban-panel-apply-restriction = Apply restriction
ban-panel-submitting = Submitting…
ban-panel-invalid-duration = Invalid duration (whole minutes)
ban-panel-invalid-selection = Check the ban type, severity, roles and reason.
ban-panel-restrictions-loading = Loading restrictions…
ban-panel-restrictions-refresh-failed = The restrictions list could not be refreshed. Reopen the panel to try again.
punishment-command-failed = Could not complete the action. Check the ban list and server logs before trying again.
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
ban-list-punishment-bans = Restrictions
player-panel-active-punishments = Active restrictions: { $count }
cmd-punishment-ban-hint-webhook-reason = [public reason]
punishment-ban-no-dclass-slots = No D-class slots are available. You may remain observing until a slot opens.
punishment-ban-expired = Your restriction { $type } (#{ $id }) has expired.
admin-notes-unknown-ban = [Unknown ban type { $type }] { $reason }
