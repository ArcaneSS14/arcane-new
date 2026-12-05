using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Content.Shared.Localizations
{
    public sealed partial class ContentLocalizationManager
    {
        [Dependency] private ILocalizationManager _loc = default!;

        // If you want to change your codebase's language, do it here.
        public const string DefaultCulture = "ru-RU"; // Arcane-Edit: private Culture > shared content and client default

        // Arcane-Start: register each loaded Fluent bundle once, including cultures selected at runtime.
        private const string EnglishCulture = "en-US";
        private readonly HashSet<string> _initializedCultures = new(StringComparer.OrdinalIgnoreCase);
        // Arcane-End

        /// <summary>
        /// Custom format strings used for parsing and displaying minutes:seconds timespans.
        /// </summary>
        public static readonly string[] TimeSpanMinutesFormats = new[]
        {
            @"m\:ss",
            @"mm\:ss",
            @"%m",
            @"mm"
        };

        // Arcane-Edit-Start: register content functions for every culture loaded at runtime.
        public void Initialize()
        {
            var culture = CultureInfo.GetCultureInfo(DefaultCulture);
            _loc.SetCulture(culture);
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            LoadCulture(culture);

            var english = CultureInfo.GetCultureInfo(EnglishCulture);
            if (!culture.Equals(english))
            {
                LoadCulture(english);
                _loc.SetFallbackCulture(english);
            }
        }

        public void LoadCulture(CultureInfo culture)
        {
            if (!_loc.HasCulture(culture))
                _loc.LoadCulture(culture);

            if (!_initializedCultures.Add(culture.Name))
                return;

            RegisterContentFunctions(culture);

            /*
             * The following language functions are specific to the english localization. When working on your own
             * localization you should NOT modify these, instead add new functions specific to your language/culture.
             * This ensures the english translations continue to work as expected when fallbacks are needed.
             */
            if (!culture.Name.Equals(EnglishCulture, StringComparison.OrdinalIgnoreCase))
                return;

            _loc.AddFunction(culture, "MAKEPLURAL", FormatMakePlural);
            _loc.AddFunction(culture, "MANY", FormatMany);
        }
        // Arcane-Edit-End

        // Arcane-Start: both Fluent bundles must have the shared content functions.
        private void RegisterContentFunctions(CultureInfo culture)
        {
            _loc.AddFunction(culture, "PRESSURE", FormatPressure);
            _loc.AddFunction(culture, "POWERWATTS", FormatPowerWatts);
            _loc.AddFunction(culture, "POWERJOULES", FormatPowerJoules);
            // NOTE: ENERGYWATTHOURS() still takes a value in joules, but formats as watt-hours.
            _loc.AddFunction(culture, "ENERGYWATTHOURS", FormatEnergyWattHours);
            _loc.AddFunction(culture, "UNITS", args => FormatUnits(culture, args));
            _loc.AddFunction(culture, "TOSTRING", args => FormatToString(culture, args));
            _loc.AddFunction(culture, "LOC", FormatLoc);
            _loc.AddFunction(culture, "NATURALFIXED", args => FormatNaturalFixed(culture, args));
            _loc.AddFunction(culture, "NATURALPERCENT", args => FormatNaturalPercent(culture, args));
            _loc.AddFunction(culture, "PLAYTIME", FormatPlaytime);
        }
        // Arcane-End

        private ILocValue FormatMany(LocArgs args)
        {
            var count = ((LocValueNumber) args.Args[1]).Value;

            if (Math.Abs(count - 1) < 0.0001f)
            {
                return (LocValueString) args.Args[0];
            }
            else
            {
                return (LocValueString) FormatMakePlural(args);
            }
        }

        private ILocValue FormatNaturalPercent(CultureInfo culture, LocArgs args) // Arcane-Edit: (LocArgs args) > (CultureInfo culture, LocArgs args)
        {
            var number = ((LocValueNumber) args.Args[0]).Value * 100;
            var maxDecimals = (int)Math.Floor(((LocValueNumber) args.Args[1]).Value);
            var formatter = (NumberFormatInfo)NumberFormatInfo.GetInstance(culture).Clone(); // Arcane-Edit: GetInstance(CultureInfo.GetCultureInfo(Culture)) > GetInstance(culture)
            formatter.NumberDecimalDigits = maxDecimals;
            return new LocValueString(string.Format(formatter, "{0:N}", number).TrimEnd('0').TrimEnd(char.Parse(formatter.NumberDecimalSeparator)) + "%");
        }

        private ILocValue FormatNaturalFixed(CultureInfo culture, LocArgs args) // Arcane-Edit: (LocArgs args) > (CultureInfo culture, LocArgs args)
        {
            var number = ((LocValueNumber) args.Args[0]).Value;
            var maxDecimals = (int)Math.Floor(((LocValueNumber) args.Args[1]).Value);
            var formatter = (NumberFormatInfo)NumberFormatInfo.GetInstance(culture).Clone(); // Arcane-Edit: GetInstance(CultureInfo.GetCultureInfo(Culture)) > GetInstance(culture)
            formatter.NumberDecimalDigits = maxDecimals;
            return new LocValueString(string.Format(formatter, "{0:N}", number).TrimEnd('0').TrimEnd(char.Parse(formatter.NumberDecimalSeparator)));
        }

        private static readonly Regex PluralEsRule = new("^.*(s|sh|ch|x|z)$");

        private ILocValue FormatMakePlural(LocArgs args)
        {
            var text = ((LocValueString) args.Args[0]).Value;
            var split = text.Split(" ", 1);
            var firstWord = split[0];
            if (PluralEsRule.IsMatch(firstWord))
            {
                if (split.Length == 1)
                    return new LocValueString($"{firstWord}es");
                else
                    return new LocValueString($"{firstWord}es {split[1]}");
            }
            else
            {
                if (split.Length == 1)
                    return new LocValueString($"{firstWord}s");
                else
                    return new LocValueString($"{firstWord}s {split[1]}");
            }
        }

        // TODO: allow fluent to take in lists of strings so this can be a format function like it should be.
        /// <summary>
        /// Formats a list using the active locale's conjunction. <!-- Arcane-Edit: English grammar > active locale conjunction -->
        /// </summary>
        public static string FormatList(List<string> list)
        {
            return list.Count switch
            {
                <= 0 => string.Empty,
                1 => list[0],
                // Arcane-Edit-Start: let the locale control the conjunction and punctuation.
                2 => Loc.GetString("zzzz-fmt-list-and-pair", ("first", list[0]), ("last", list[1])),
                _ => Loc.GetString("zzzz-fmt-list-and-end",
                    ("head", string.Join(Loc.GetString("zzzz-fmt-list-separator"), list.GetRange(0, list.Count - 1))),
                    ("last", list[^1]))
                // Arcane-Edit-End
            };
        }

        /// <summary>
        /// Formats a list of alternatives according to the active locale. <!-- Arcane-Edit: English grammar > active locale alternatives -->
        /// </summary>
        public static string FormatListToOr(List<string> list)
        {
            return list.Count switch
            {
                <= 0 => string.Empty,
                1 => list[0],
                // Arcane-Edit-Start: let the locale control the conjunction and punctuation.
                2 => Loc.GetString("zzzz-fmt-list-or-pair", ("first", list[0]), ("last", list[1])),
                _ => Loc.GetString("zzzz-fmt-list-or-end",
                    ("head", string.Join(Loc.GetString("zzzz-fmt-list-separator"), list.GetRange(0, list.Count - 1))),
                    ("last", list[^1]))
                // Arcane-Edit-End
            };
        }

        /// <summary>
        /// Formats a direction struct as a human-readable string.
        /// </summary>
        public static string FormatDirection(Direction dir)
        {
            return Loc.GetString($"zzzz-fmt-direction-{dir.ToString()}");
        }

        /// <summary>
        /// Formats playtime as hours and minutes.
        /// </summary>
        public static string FormatPlaytime(TimeSpan time)
        {
            time = TimeSpan.FromMinutes(Math.Ceiling(time.TotalMinutes));
            var hours = (int)time.TotalHours;
            var minutes = time.Minutes;
            return Loc.GetString($"zzzz-fmt-playtime", ("hours", hours), ("minutes", minutes));
        }

        private static ILocValue FormatLoc(LocArgs args)
        {
            var id = ((LocValueString) args.Args[0]).Value;

            return new LocValueString(Loc.GetString(id, args.Options.Select(x => (x.Key, x.Value.Value!)).ToArray()));
        }

        private static ILocValue FormatToString(CultureInfo culture, LocArgs args)
        {
            var arg = args.Args[0];
            var fmt = ((LocValueString) args.Args[1]).Value;

            var obj = arg.Value;
            if (obj is IFormattable formattable)
                return new LocValueString(formattable.ToString(fmt, culture));

            return new LocValueString(obj?.ToString() ?? "");
        }

        private static ILocValue FormatUnitsGeneric(
            LocArgs args,
            string mode,
            Func<double, double>? transformValue = null)
        {
            const int maxPlaces = 5; // Matches amount in _lib.ftl
            var pressure = ((LocValueNumber) args.Args[0]).Value;

            if (transformValue != null)
                pressure = transformValue(pressure);

            var places = 0;
            while (pressure > 1000 && places < maxPlaces)
            {
                pressure /= 1000;
                places += 1;
            }

            return new LocValueString(Loc.GetString(mode, ("divided", pressure), ("places", places)));
        }

        private static ILocValue FormatPressure(LocArgs args)
        {
            return FormatUnitsGeneric(args, "zzzz-fmt-pressure");
        }

        private static ILocValue FormatPowerWatts(LocArgs args)
        {
            return FormatUnitsGeneric(args, "zzzz-fmt-power-watts");
        }

        private static ILocValue FormatPowerJoules(LocArgs args)
        {
            return FormatUnitsGeneric(args, "zzzz-fmt-power-joules");
        }

        private static ILocValue FormatEnergyWattHours(LocArgs args)
        {
            const double joulesToWattHours = 1.0 / 3600;

            return FormatUnitsGeneric(args, "zzzz-fmt-energy-watt-hours", joules => joules * joulesToWattHours);
        }

        private static ILocValue FormatUnits(CultureInfo culture, LocArgs args) // Arcane-Edit: format with the calling bundle culture.
        {
            if (!Units.Types.TryGetValue(((LocValueString) args.Args[0]).Value, out var ut))
                throw new ArgumentException($"Unknown unit type {((LocValueString) args.Args[0]).Value}");

            var fmtstr = ((LocValueString) args.Args[1]).Value;

            double max = Double.NegativeInfinity;
            var iargs = new double[args.Args.Count - 1];
            for (var i = 2; i < args.Args.Count; i++)
            {
                var n = ((LocValueNumber) args.Args[i]).Value;
                if (n > max)
                    max = n;

                iargs[i - 2] = n;
            }

            if (!ut.TryGetUnit(max, out var mu))
                throw new ArgumentException("Unit out of range for type");

            var fargs = new object[iargs.Length];

            for (var i = 0; i < iargs.Length; i++)
                fargs[i] = iargs[i] * mu.Factor;

            fargs[^1] = Loc.GetString($"units-{mu.Unit.ToLower()}");

            // Before anyone complains about "{"+"${...}", at least it's better than MS's approach...
            // https://docs.microsoft.com/en-us/dotnet/standard/base-types/composite-formatting#escaping-braces
            // Note that the closing brace isn't replaced so that format specifiers can be applied.
            var res = String.Format(
                culture, // Arcane
                fmtstr.Replace("{UNIT", "{" + $"{fargs.Length - 1}"),
                fargs
            );

            return new LocValueString(res);
        }

        private static ILocValue FormatPlaytime(LocArgs args)
        {
            var time = TimeSpan.Zero;
            if (args.Args is { Count: > 0 } && args.Args[0].Value is TimeSpan timeArg)
            {
                time = timeArg;
            }
            return new LocValueString(FormatPlaytime(time));
        }
    }
}
