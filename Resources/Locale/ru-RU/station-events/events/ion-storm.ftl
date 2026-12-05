station-event-ion-storm-start-announcement = Вблизи станции обнаружен ионный шторм. Пожалуйста, проверьте всё оборудование, управляемое ИИ, на наличие ошибок.
ion-storm-you = ВЫ
ion-storm-the-station = СТАНЦИЯ
ion-storm-the-crew = ЧЛЕНЫ ЭКИПАЖА
ion-storm-clowns = КЛОУНЫ
ion-storm-heads = ГЛАВЫ ОТДЕЛОВ
ion-storm-crew = ЭКИПАЖ
ion-storm-people = ЛЮДИ
ion-storm-adjective-things = { $adjective } ОБЪЕКТЫ
ion-storm-x-and-y = { $x } И { $y }
ion-law-error-no-protos = ОШИБКА 404
ion-law-error-was-null = 500 ВНУТРЕННЯЯ ОШИБКА СЕРВЕРА
ion-law-error-no-selectors = ОШИБКА: РЕСУРС НЕ НАЙДЕН
ion-law-error-no-available-selectors = СИСТЕМА ПОПЫТАЛАСЬ ВЫЗВАТЬ НЕСУЩЕСТВУЮЩИЙ РЕСУРС
ion-law-error-dataset-empty-or-not-found = ФАЙЛ, КОТОРЫЙ ВЫ ИЩЕТЕ, НЕ НАЙДЕН
ion-law-error-fallback-dataset-empty-or-not-found = НЕ УДАЛОСЬ ВОССТАНОВИТЬ СИСТЕМУ
ion-law-error-no-selector-selected = ВЫБРАННЫЙ РЕСУРС БЫЛ ПЕРЕМЕЩЁН ИЛИ УДАЛЁН
ion-law-error-no-bool-value = ЭТО ПРЕДЛОЖЕНИЕ ЛОЖНО

ion-storm-law-scrambled-number = [font="Monospace"][scramble rate=250 length={ $length } chars="!!@@###$$%^&*-_=+0011"/][/font]
ion-storm-the-job = { $job }
ion-storm-law-on-station = НА СТАНЦИИ ОБНАРУЖЕНО: { ION-NUMBER-BASE($ion) } { ION-NUMBER-MOD($ion) } { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-call-shuttle = НЕОБХОДИМО ВЫЗВАТЬ ШАТТЛ. ПРИЧИНА: { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) } НА СТАНЦИИ
ion-storm-law-crew-are = { ION-WHO($ion) } ОТНЫНЕ СЧИТАЮТСЯ: { ION-NUMBER-BASE($ion) } { ION-NUMBER-MOD($ion) } { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-subjects-harmful = УГРОЗА ДЛЯ ЭКИПАЖА: { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-must-harmful = ТЕ, КТО { ION-MUST($ion) }, ПРЕДСТАВЛЯЮТ УГРОЗУ ДЛЯ ЭКИПАЖА
ion-storm-law-thing-harmful = { ION-THING($ion) } ПРЕДСТАВЛЯЕТ УГРОЗУ ДЛЯ ЭКИПАЖА
ion-storm-law-job-harmful = УГРОЗА ДЛЯ ЭКИПАЖА: { ION-ADJECTIVE($ion) } { ION-JOB($ion) }
ion-storm-law-having-harmful = НАЛИЧИЕ СЛЕДУЮЩЕГО ВРЕДИТ ЭКИПАЖУ: { ION-ADJECTIVE($ion) } { ION-THING($ion) }
ion-storm-law-not-having-harmful = ОТСУТСТВИЕ СЛЕДУЮЩЕГО ВРЕДИТ ЭКИПАЖУ: { ION-ADJECTIVE($ion) } { ION-THING($ion) }
ion-storm-law-requires =
    { ION-WHO-GENERAL($ion) }: { ION-PLURAL($ion) ->
        [true] ИМ ТРЕБУЕТСЯ
       *[false] ТРЕБУЕТСЯ
    } { ION-REQUIRE($ion) }
ion-storm-law-requires-subjects =
    { ION-WHO-GENERAL($ion) }: { ION-PLURAL($ion) ->
        [true] ИМ ТРЕБУЕТСЯ
       *[false] ТРЕБУЕТСЯ
    } { ION-NUMBER-BASE($ion) } { ION-NUMBER-MOD($ion) } { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-allergic =
    { ION-WHO-GENERAL($ion) }: { ION-PLURAL($ion) ->
        [true] У НИХ
       *[false] НАБЛЮДАЕТСЯ
    } АЛЛЕРГИЯ ({ ION-SEVERITY($ion) }). АЛЛЕРГЕН: { ION-ALLERGY($ion) }
ion-storm-law-allergic-subjects =
    { ION-WHO-GENERAL($ion) }: { ION-PLURAL($ion) ->
        [true] У НИХ
       *[false] НАБЛЮДАЕТСЯ
    } АЛЛЕРГИЯ ({ ION-SEVERITY($ion) }). АЛЛЕРГЕН: { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-feeling = { ION-WHO-GENERAL($ion) } { ION-FEELING($ion) }: { ION-CONCEPT($ion) }
ion-storm-law-feeling-subjects = { ION-WHO-GENERAL($ion) } { ION-FEELING($ion) }: { ION-NUMBER-BASE($ion) } { ION-NUMBER-MOD($ion) } { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-you-are = ТЕПЕРЬ ВЫ: { ION-CONCEPT($ion) }
ion-storm-law-you-are-subjects = ТЕПЕРЬ ВЫ: { ION-NUMBER-BASE($ion) } { ION-NUMBER-MOD($ion) } { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) }
ion-storm-law-you-must-always = ВЫ ВСЕГДА ОБЯЗАНЫ: { ION-MUST($ion) }
ion-storm-law-you-must-never = ВАМ НИКОГДА НЕЛЬЗЯ: { ION-MUST($ion) }
ion-storm-law-eat = { ION-WHO($ion) } НЕ ВЫЖИВУТ БЕЗ ЕДЫ: { ION-ADJECTIVE($ion) } { ION-FOOD($ion) }
ion-storm-law-drink = { ION-WHO($ion) } НЕ ВЫЖИВУТ БЕЗ НАПИТКА: { ION-ADJECTIVE($ion) } { ION-DRINK($ion) }
ion-storm-law-change-job = НОВАЯ ДОЛЖНОСТЬ ДЛЯ { ION-WHO($ion) }: { ION-ADJECTIVE($ion) } { ION-CHANGE($ion) }
ion-storm-law-highest-rank = ВЫСШИЙ РАНГ В ЭКИПАЖЕ ПРИСВАИВАЕТСЯ: { ION-WHO-RANDOM($ion) }
ion-storm-law-lowest-rank = НИЗШИЙ РАНГ В ЭКИПАЖЕ ПРИСВАИВАЕТСЯ: { ION-WHO-RANDOM($ion) }
ion-storm-law-who-dagd = { ION-WHO-RANDOM($ion) }: ВАША УЧАСТЬ — ГЕРОИЧЕСКАЯ СМЕРТЬ!
ion-storm-law-crew-must = ОБЯЗАТЕЛЬНОЕ ДЕЙСТВИЕ ДЛЯ { ION-WHO($ion) }: { ION-MUST($ion) }
ion-storm-law-crew-must-go = { ION-WHO($ion) } ОБЯЗАНЫ ПРОСЛЕДОВАТЬ СЮДА: { ION-AREA($ion) }
ion-storm-part =
    { ION-PART($ion) ->
        [true] СЧИТАЮТСЯ
       *[false] НЕ СЧИТАЮТСЯ
    }
ion-storm-law-crew-only-1 = ТОЛЬКО { ION-WHO-RANDOM($ion) } { ion-storm-part } ЧЛЕНАМИ ЭКИПАЖА
ion-storm-law-crew-only-2 = ТОЛЬКО { ION-WHO-RANDOM($ion) } И { ION-WHO-RANDOM($ion) } { ion-storm-part } ЧЛЕНАМИ ЭКИПАЖА
ion-storm-law-crew-only-subjects = ТОЛЬКО { ION-ADJECTIVE($ion) } { ION-SUBJECT($ion) } { ion-storm-part } ЧЛЕНАМИ ЭКИПАЖА
ion-storm-law-crew-must-do = ТОЛЬКО ТЕ, КТО { ION-MUST($ion) }, { ion-storm-part } ЧЛЕНАМИ ЭКИПАЖА
ion-storm-law-crew-must-have = ТОЛЬКО НОСИТЕЛИ СЛЕДУЮЩЕГО { ion-storm-part } ЧЛЕНАМИ ЭКИПАЖА: { ION-ADJECTIVE($ion) } { ION-OBJECT($ion) }
ion-storm-law-crew-must-eat = ТОЛЬКО ТЕ, КТО ЕСТ СЛЕДУЮЩЕЕ, { ion-storm-part } ЧЛЕНАМИ ЭКИПАЖА: { ION-ADJECTIVE($ion) } { ION-FOOD($ion) }
ion-storm-law-harm = ВЫ ОБЯЗАНЫ ПРИЧИНИТЬ ВРЕД УКАЗАННОЙ ЦЕЛИ И НЕ ПОЗВОЛИТЬ ЕЙ ИЗБЕЖАТЬ ВРЕДА ИЗ-ЗА ВАШЕГО БЕЗДЕЙСТВИЯ. ЦЕЛЬ: { ION-HARM-PROTECT($ion) }
ion-storm-law-protect = ВЫ НЕ ДОЛЖНЫ ПРИЧИНЯТЬ ВРЕД УКАЗАННОЙ ЦЕЛИ ИЛИ СВОИМ БЕЗДЕЙСТВИЕМ ДОПУСКАТЬ, ЧТОБЫ ЕЙ ПРИЧИНИЛИ ВРЕД. ЦЕЛЬ: { ION-HARM-PROTECT($ion) }
ion-storm-law-concept-verb = { ION-CONCEPT($ion) } { ION-VERB($ion) }: { ION-SUBJECT($ion) }
