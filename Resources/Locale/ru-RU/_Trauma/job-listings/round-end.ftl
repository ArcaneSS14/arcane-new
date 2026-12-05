job-listings-round-end =
    { $name }: { $count ->
        [1] выполнено 1 поручение
       *[other] выполнено поручений: { $count }
    }. Получено репутации: { $reputation }. Звание: [color=red]{ $title }[/color].
