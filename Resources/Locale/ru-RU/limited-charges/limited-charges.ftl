limited-charges-max-charges = Имеет [color=green]максимум[/color] зарядов.
limited-charges-recharging =
    До нового заряда { $seconds ->
        [one] осталась [color=yellow]{ $seconds }[/color] секунда.
        [few] осталось [color=yellow]{ $seconds }[/color] секунды.
       *[other] осталось [color=yellow]{ $seconds }[/color] секунд.
    }
limited-charges-no-charges = Не осталось зарядов!

limited-charges-charges-remaining =
    { $charges ->
        [one] Остался [color=fuchsia]{ $charges }[/color] заряд.
        [few] Осталось [color=fuchsia]{ $charges }[/color] заряда.
        [many] Осталось [color=fuchsia]{ $charges }[/color] зарядов.
       *[other] Осталось [color=fuchsia]{ $charges }[/color] заряда.
    }
