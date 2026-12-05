-entity-heater-setting-name =
    { $setting ->
        [off] выкл
        [low] низкий
        [medium] средний
        [high] высокий
       *[other] неизвестно
    }
entity-heater-examined =
    Выбран режим { $setting ->
        [off] [color=gray]{ -entity-heater-setting-name(setting: "off") }[/color]
        [low] [color=yellow]{ -entity-heater-setting-name(setting: "low") }[/color]
        [medium] [color=orange]{ -entity-heater-setting-name(setting: "medium") }[/color]
        [high] [color=red]{ -entity-heater-setting-name(setting: "high") }[/color]
       *[other] [color=purple]{ -entity-heater-setting-name(setting: "other") }[/color]
    }.

entity-heater-switch-setting = Переключить на режим «{ -entity-heater-setting-name(setting: $setting) }»
entity-heater-switched-setting = Включён режим «{ -entity-heater-setting-name(setting: $setting) }».
