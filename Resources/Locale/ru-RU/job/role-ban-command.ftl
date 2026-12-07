cmd-roleban-desc = Запрещает пользователю играть на роли
cmd-roleban-hint-4 = [продолжительность в минутах, не указывать или 0 для навсегда]
cmd-roleban-hint-duration-1 = Навсегда
cmd-roleban-hint-duration-2 = 1 день
cmd-roleban-hint-duration-3 = 3 дня
cmd-roleban-hint-duration-4 = 1 неделя
cmd-roleban-hint-duration-5 = 2 недели
cmd-roleban-hint-duration-6 = 1 месяц
cmd-roleunban-desc = Возвращает пользователю возможность играть на роли
cmd-roleunban-help = Использование: roleunban <role ban id>
cmd-roleunban-unable-to-parse-id =
    Не удалось спарсить { $id } как ban id integer.
    { $help }
cmd-rolebanlist-desc = Список запретов ролей игрока
cmd-rolebanlist-help = Использование: <name or user ID> [include unbanned]
cmd-roleban-minutes-parse = { $time } — недопустимое количество минут.\n{ $help }
cmd-roleban-arg-count = Недопустимое количество аргументов.
cmd-roleban-job-parse = Работа { $job } не существует.
cmd-roleban-name-parse = Невозможно найти игрока с таким именем.
cmd-roleban-success = { $target } запрещено играть на роли { $role } по причине { $reason } { $length }.
cmd-roleban-inf = навсегда
cmd-roleban-until = до { $expires }
cmd-departmentban-desc = Запрещает пользователю играть на ролях, входящих в отдел

cmd-roleban-help = Использование: roleban <имя или ID пользователя> <должность> <причина> [срок в минутах; 0 или пустое значение для бессрочного запрета] [серьёзность] [другая причина для вебхука]
cmd-roleban-hint-1 = <имя или ID пользователя>
cmd-roleban-hint-2 = <должность>
cmd-roleban-hint-3 = <причина>
cmd-roleban-hint-5 = [серьёзность]
cmd-roleunban-hint-1 = <ID запрета на должность>
cmd-rolebanlist-hint-1 = <имя или ID пользователя>
cmd-rolebanlist-hint-2 = [включая снятые запреты]
cmd-departmentban-help = Использование: departmentban <имя или ID пользователя> <отдел> <причина> [срок в минутах; 0 или пустое значение для бессрочного запрета] [серьёзность] [другая причина для вебхука]

cmd-roleban-severity-parse =
    Недопустимая степень серьёзности: «{ $severity }».
    { $help }
