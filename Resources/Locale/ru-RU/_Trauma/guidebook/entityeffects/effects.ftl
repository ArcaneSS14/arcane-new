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

entity-effect-guidebook-delete-entity =
    { $chance ->
        [1] удаляет цель
       *[other] удалить цель
    }
entity-effect-guidebook-force-equip-clothing =
    { $chance ->
        [1] принудительно надевает
       *[other] принудительно надеть
    } { A($name) } на цель, в слот «{ $slot }»
entity-effect-guidebook-part-add-slot =
    { $chance ->
        [1] добавляет
       *[other] добавить
    } слот «{ $slot }» в выбранной части тела
entity-effect-guidebook-insert-new-organ =
    { $chance ->
        [1] помещает
       *[other] поместить
    } орган «{ $organ }» в выбранную часть тела
entity-effect-guidebook-make-traitor =
    { $chance ->
        [1] делает цель предателем
       *[other] сделать цель предателем
    }
entity-effect-guidebook-infect-disease =
    { $chance ->
        [1] заражает
       *[other] заразить
    } цель болезнью «{ $disease }»
entity-effect-guidebook-add-marking =
    { $chance ->
        [1] добавляет
       *[other] добавить
    } цели отметину «{ $marking }»
entity-effect-guidebook-remove-marking =
    { $chance ->
        [1] удаляет
       *[other] удалить
    } у цели отметину «{ $marking }»
entity-effect-guidebook-speak = Вызывает непроизвольную речь
entity-effect-guidebook-scale-entity = Меняет размер цели с коэффициентом ({ $x }, { y })
entity-effect-guidebook-attack-self =
    { $chance ->
        [1] заставляет
       *[other] заставить
    } цель { $canUse ->
        [true] атаковать себя
       *[false] ударить себя кулаком
    }
entity-effect-guidebook-attack-others =
    { $chance ->
        [1] заставляет
       *[other] заставить
    } цель атаковать случайный объект поблизости
entity-effect-guidebook-start-use-delay =
    { $chance ->
        [1] активирует
       *[other] активировать
    } у цели задержку использования «{ $id }»
entity-effect-guidebook-part-remove-slot =
    { $chance ->
        [1] удаляет
       *[other] удалить
    } слот «{ $slot }» из выбранной части тела
entity-effect-guidebook-remove-part =
    { $chance ->
        [1] отделяет
       *[other] отделить
    } часть тела от цели
entity-effect-guidebook-set-standing =
    { $chance ->
        [1] заставляет
       *[other] заставить
    } цель { $standing ->
        [true] встать
       *[other] упасть
    }
entity-effect-guidebook-relay-random-part = Для случайной части тела: { $effect }
entity-effect-guidebook-nothing =
    { $chance ->
        [1] никогда ничего не происходит
       *[other] ничего не произойдёт
    }
entity-effect-guidebook-scramble-dna =
    { $chance ->
        [1] перемешивает
       *[other] перемешать
    } мутации цели
entity-effect-guidebook-move-organ =
    { $chance ->
        [1] перемещает
       *[other] переместить
    } орган цели «{ $organ }» в «{ $dest }»
entity-effect-guidebook-heal-bone-damage =
    { $chance ->
        [1] исцеляет
       *[other] исцелить
    } { NATURALFIXED($amount, 2) } ед. повреждения костей
