health-analyzer-report-title = Medical scan report
health-analyzer-report-patient = Patient: { $name }
health-analyzer-report-species = Species: { $species }
health-analyzer-report-pulse = Pulse: { $value }
health-analyzer-report-conditions = Conditions
health-analyzer-report-damage = Damage by group and type
health-analyzer-report-parts = Body parts and wounds
health-analyzer-report-organs = Internal organs
health-analyzer-report-chemicals = Chemicals detected
health-analyzer-report-blood = Bloodstream
health-analyzer-report-low-blood = Dangerously low blood level.
health-analyzer-report-none = None detected.
health-analyzer-report-nerve-damage = Nerve damage: { $part }.
health-analyzer-report-part = { $name }: { $severity }
health-analyzer-report-bleeding = Active bleeding
health-analyzer-report-wound = { $type } wound: { $severity } ({ $points })
health-analyzer-report-organ = { $name }: { $capacity } function
health-analyzer-report-reagent = { $name }: { $quantity } u
health-analyzer-report-severity =
    { $severity ->
        [healthy] Healthy
        [healed] Healed
        [minor] Minor
        [moderate] Moderate
        [severe] Severe
        [critical] Critical
        [mangled] Mangled
        [severed] Missing
        [loss] Destroyed
       *[other] Unknown
    }
health-analyzer-report-print-cooldown = The scanner is not ready to print another report yet.
