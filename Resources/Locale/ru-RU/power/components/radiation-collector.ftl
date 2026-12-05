power-radiation-collector-enabled =
    Находится в режиме [color={ $state ->
        [true] darkgreen]вкл
       *[false] darkred]выкл
    }[/color].

power-radiation-collector-gas-tank-missing = Гнездо баллона с фороном [color=darkred]пусто[/color].
power-radiation-collector-gas-tank-present =
    Гнездо баллона с фороном [color=darkgreen]занято[/color]. Индикатор заполненности баллона: [color={ $fullness ->
       *[0] red]пусто
        [1] red]мало
        [2] yellow]наполовину
        [3] lime]полный
    }[/color].
