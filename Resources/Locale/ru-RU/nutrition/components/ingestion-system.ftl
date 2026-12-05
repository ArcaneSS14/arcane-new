ingestion-you-need-to-hold-utensil = Вам нужна { $utensil }, чтобы есть это!
ingestion-try-use-is-empty = { CAPITALIZE($entity) } пуст!
ingestion-try-use-wrong-utensil = Вы не можете { $verb } { $food } с помощью { $utensil }.
ingestion-remove-mask = Сперва снимите { $entity }.
ingestion-you-cannot-ingest-any-more = Вы не можете больше { $verb }!
ingestion-cant-digest = Вы не сможете переварить { $entity }!
ingestion-verb-food = Есть
ingestion-verb-drink = Пить
-edible-satiated =
    { $satiated ->
        [true] { " " }Вам кажется вы не можете больше { $verb }.
       *[false] { "" }
    }
edible-nom-other = Ням.
edible-slurp-other = Сёрб.
edible-gulp = Глоть. { $flavors }
edible-gulp-other = Глоть.
edible-has-used-storage = Вы не можете { $verb } { $food }, пока внутри что-то есть.
edible-noun-edible = съедобное
edible-noun-food = еда
edible-noun-drink = напиток
edible-noun-pill = таблетка
edible-verb-edible = поглощать
edible-verb-food = есть
edible-verb-drink = пить
edible-verb-pill = глотать
edible-force-feed = { CAPITALIZE($user) } пытается заставить вас что-то { $verb }!
edible-force-feed-success-user = Вы успешно накормили { $target }

edible-nom = Ням. { $flavors }{ -edible-satiated(satiated: $satiated, verb: "есть") }
edible-slurp = Хлюп. { $flavors }{ -edible-satiated(satiated: $satiated, verb: "пить") }
edible-swallow = Вы проглатываете { $food }. { -edible-satiated(satiated: $satiated, verb: "глотать") }
edible-force-feed-success = { CAPITALIZE($user) } заставляет вас { $verb } что-то! { $flavors }{ -edible-satiated(satiated: $satiated, verb: $verb) }

ingestion-other-cannot-ingest-any-more = { CAPITALIZE($target) } больше не может это { $verb }!
ingestion-cant-digest-other = { CAPITALIZE($target) } не может переварить: { $entity }!
