genome-extractor-examine =
    { $empty ->
        [true] Экстрактор пуст и готов к использованию.
       *[other] Внутри хранится геном.
    }
genome-extractor-fail-full = { CAPITALIZE(THE($item)) } уже содержит генетический материал ({ $item })!
genome-extractor-fail-dead = { CAPITALIZE($target) }: признаков жизни нет!
genome-extractor-fail-genetic = { CAPITALIZE(POSS-ADJ($target)) } гены повреждены!
