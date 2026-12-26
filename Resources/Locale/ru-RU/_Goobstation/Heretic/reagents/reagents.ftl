flavor-complex-ether = освежающее

reagent-name-eldritch = жуткая эссенция
reagent-desc-eldritch = Странная жидкость, нарушающая законы физики. Заряжает энергией и исцеляет тех, кто способен заглянуть за пределы хрупкой реальности, но невероятно опасна для неверных.
reagent-physical-desc-eldritch = жуткая
reagent-physical-desc-crucible-soul = потусторонней
reagent-physical-desc-marshal = мучительной
flavor-complex-eldritch = Вл'к'с'ла
flavor-complex-marshal = болезненной

reagent-name-crucible-soul = душа тигля
reagent-desc-crucible-soul = Ярко-оранжевая полупрозрачная жидкость. Позволяет проходить через стены. Когда эффект закончится, вы перенесётесь на прежнее место.
reagent-name-clarity = сумерки и рассвет
reagent-desc-clarity = Тускло-жёлтая жидкость. Будто то бледнеет, то вновь становится отчётливой через равные промежутки. Позволяет видеть сквозь стены и предметы.
reagent-name-marshal = раненый солдат
reagent-desc-marshal = Тёмная бесцветная жидкость. Усиливает вас физически: чем сильнее вы ранены, тем мощнее атаки и меньше получаемый урон. Удары в ближнем бою восстанавливают здоровье и выносливость, но вы постепенно получаете урон, тем быстрее, чем здоровее.
reagent-name-ether = эфир новорождённого
reagent-desc-ether = Густая зелёная жидкость, от которой мутит. Полностью восстанавливает тело, а затем погружает в непробудный сон на целую минуту.
reagent-name-eldritch-rust = потусторонняя ржавчина
reagent-desc-eldritch-rust = Густая буро-коричневая жижа с комками.
entity-condition-guidebook-heretic-or-ghoul = цель — еретик или упырь
entity-condition-guidebook-not-heretic-or-ghoul = цель — не еретик и не упырь
entity-condition-guidebook-environment-temperature =
    температура окружающей среды { $invert ->
        [true] не ниже
       *[false] не выше
    } { $threshold } градусов
entity-condition-guidebook-has-body-part =
    у цели { $invert ->
        [true] отсутствует
       *[false] имеется
    } часть тела: { $part }
entity-condition-guidebook-on-fire =
    цель { $invert ->
        [true] не горит
       *[false] горит
    }
reagent-effect-guidebook-has-status-effect =
    эффект «{ $effect }» { $invert ->
        [true] отсутствует
       *[false] присутствует
    }
entity-condition-guidebook-nullrod-protected = цель защищена нуль-жезлом
entity-condition-guidebook-nullrod-not-protected = цель не защищена нуль-жезлом
reagent-effect-guidebook-deconvert-ghoul = возвращает упырю прежнюю форму
reagent-physical-desc-clarity = прозрачные
reagent-physical-desc-ether = вызывающие онемение
reagent-physical-desc-rusty = ржавые
flavor-complex-crucible-soul = словно что-то с дальних равнин
flavor-complex-clarity = как глаза
flavor-complex-rust = как гнилая медь
crucible-soul-effect-examine-message =
    { "[" }color=#fb793a]{ CAPITALIZE($ent) } { GENDER($ent) ->
        [epicene] кажется, лишь отчасти здесь.
       *[other] кажется, лишь отчасти здесь.
    }[/color]
wounded-solider-effect-examine-message = [color=#5e718e]{ CAPITALIZE($ent) } в состоянии неугасающего бешенства.[/color]
