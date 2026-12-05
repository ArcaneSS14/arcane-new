entity-effect-guidebook-add-to-chemicals =
    { $chance ->
        [1]
            { $deltasign ->
                [1] Добавляет
               *[-1] Удаляет
            }
       *[other]
            { $deltasign ->
                [1] добавить
               *[-1] удалить
            }
    } { NATURALFIXED($amount, 2) }ед. { $reagent } { $deltasign ->
        [1] в кровь
       *[-1] из крови
    }
