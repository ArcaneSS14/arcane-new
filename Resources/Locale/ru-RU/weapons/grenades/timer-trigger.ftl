verb-trigger-timer-set =
    { $time } { $time ->
        [one] секунда
        [few] секунды
       *[other] секунд
    }
verb-trigger-timer-set-current =
    { $time } { $time ->
        [one] секунда
        [few] секунды
       *[other] секунд
    } (сейчас)
verb-trigger-timer-cycle = Переключить задержку
examine-trigger-timer =
    Таймер установлен на { $time } { $time ->
        [one] секунду
        [few] секунды
       *[other] секунд
    }.
popup-trigger-timer-set =
    Таймер установлен на { $time } { $time ->
        [one] секунду
        [few] секунды
       *[other] секунд
    }.
verb-start-detonation = Начать детонацию
verb-toggle-start-on-stick = Переключить автоактивацию
trigger-activated = Вы активировали { $device }.
