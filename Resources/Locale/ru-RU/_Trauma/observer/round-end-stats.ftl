observer-statistic-popularity =
    { $name ->
        [noone] В этом раунде ни за кем не наблюдали.
       *[other]
            За персонажем [color=#B0B0B0]{ $name }[/color] ([color=gray]{ $username }[/color]) в какой-то момент следило { $count } { $count ->
                [1] призрак
               *[other] призраков
            }. Интересно, что там произошло?
    }
