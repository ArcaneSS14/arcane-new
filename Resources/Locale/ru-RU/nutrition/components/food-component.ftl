food-you-need-to-hold-utensil = Вам нужна { $utensil }, чтобы есть это!
food-system-remove-mask = Сперва снимите { $entity }.
food-system-cant-digest = Вы не сможете переварить { $entity }!
food-system-verb-eat = Есть
food-system-force-feed-success-user = Вы успешно накормили { $target }

food-nom = Ням. { $flavors }

food-swallow = Вы проглатываете: { $food }. { $flavors }
food-has-used-storage = Это нельзя съесть, пока внутри что-то лежит: { $food }.
food-system-you-cannot-eat-any-more = Вы больше не можете есть!
food-system-you-cannot-eat-any-more-other = { CAPITALIZE($target) } больше не может есть!
food-system-try-use-food-is-empty = Внутри ничего нет: { $entity }!
food-system-wrong-utensil = С помощью этого прибора ({ $utensil }) не получится съесть: { $food }.
food-system-cant-digest-other = { CAPITALIZE($target) } не может переварить: { $entity }!
food-system-force-feed = { CAPITALIZE($user) } пытается вас чем-то накормить!
food-system-force-feed-success =
    { CAPITALIZE($user) } { GENDER($user) ->
        [female] заставила
        [epicene] заставили
        [male] заставил
       *[neuter] заставило
    } вас что-то съесть! { $flavors }
