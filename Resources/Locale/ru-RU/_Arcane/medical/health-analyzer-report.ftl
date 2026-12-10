health-analyzer-report-title = Медицинский отчёт
health-analyzer-report-patient = Пациент: { $name }
health-analyzer-report-species = Вид: { $species }
health-analyzer-report-pulse = Пульс: { $value }
health-analyzer-report-conditions = Состояния
health-analyzer-report-damage = Повреждения по группам и типам
health-analyzer-report-parts = Части тела и раны
health-analyzer-report-organs = Внутренние органы
health-analyzer-report-chemicals = Обнаруженные вещества
health-analyzer-report-blood = Кровоток
health-analyzer-report-low-blood = Критически низкий уровень крови.
health-analyzer-report-none = Не обнаружено.
health-analyzer-report-nerve-damage = Повреждение нервов: { $part }.
health-analyzer-report-part = { $name }: { $severity }
health-analyzer-report-bleeding = Активное кровотечение
health-analyzer-report-wound = Тип раны: { $type }; тяжесть: { $severity } ({ $points })
health-analyzer-report-organ = { $name }: { $capacity } работоспособности
health-analyzer-report-reagent = { $name }: { $quantity } ед.
health-analyzer-report-severity =
    { $severity ->
        [healthy] Без повреждений
        [healed] Заживление завершено
        [minor] Незначительные повреждения
        [moderate] Умеренные повреждения
        [severe] Тяжёлые повреждения
        [critical] Критические повреждения
        [mangled] Тяжёлое разрушение тканей
        [severed] Отсутствует
        [loss] Разрушение тканей
       *[other] Неизвестно
    }
health-analyzer-report-print-cooldown = Сканер пока не готов печатать следующий отчёт.
