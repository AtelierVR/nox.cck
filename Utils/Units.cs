using System;
using System.Collections.Generic;
using System.Globalization;
using Nox.CCK.Language;

namespace Nox.CCK.Utils {
	/// <summary>Unit system a value can be shown in.</summary>
	public enum UnitSystem {
		Metric,
		Imperial,
	}

	/// <summary>How a unit is written: its symbol ("km") or its name ("kilometers").</summary>
	public enum UnitDisplay {
		Short,
		Long,
	}

	/// <summary>What a <see cref="Unit"/> measures. Units of two dimensions never convert into each other.</summary>
	public enum Dimension {
		Length,
		Mass,
		Volume,
		Speed,
		Temperature,
		Data,
	}

	/// <summary>
	/// Units known to <see cref="Units"/>, grouped by <see cref="Nox.CCK.Utils.Dimension"/>. The data units are the
	/// binary multiples (1 KB = 1024 B) used by the operating systems and the stores. The volume units are the US
	/// ones: the regions that measure in metric already use liters, so the imperial gallons of the UK never matter.
	/// </summary>
	public enum Unit {
		Millimeter, Centimeter, Meter, Kilometer, Inch, Foot, Yard, Mile, NauticalMile,
		Gram, Kilogram, Tonne, Ounce, Pound, Stone,
		Milliliter, Liter, FluidOunce, Cup, Pint, Quart, Gallon,
		MeterPerSecond, KilometerPerHour, MilePerHour, Knot,
		Celsius, Fahrenheit, Kelvin,
		Byte, Kilobyte, Megabyte, Gigabyte, Terabyte, Petabyte,
	}

	/// <summary>
	/// Conversions and localized formatting of the quantities the interfaces show, in the spirit of the <c>Intl</c>
	/// module of JavaScript: a value is written with the separators of the language of the caller, and a magnitude
	/// picks the unit system of the region of the operating system unless the caller forces one.
	/// <para>
	/// The language defaults to <see cref="LanguageManager.CurrentLanguage"/>, itself seeded from the OS culture, and
	/// falls back to <see cref="LanguageManager.FallbackLanguage"/> when the tag is unknown to the runtime. The unit
	/// texts of the neutral language are the international symbols, which every language understands for the metric
	/// units and for the data ones except French (octets).
	/// </para>
	/// </summary>
	public static class Units {
		/// <summary>Language used when the caller does not name one.</summary>
		public static string DefaultLanguage
			=> string.IsNullOrEmpty(LanguageManager.CurrentLanguage)
				? LanguageManager.FallbackLanguage
				: LanguageManager.CurrentLanguage;

		/// <summary>
		/// System used when the caller does not force one, read from the region of the operating system (the
		/// imperial one only covers the United States, Liberia and Myanmar).
		/// </summary>
		public static UnitSystem DefaultSystem {
			get => _defaultSystem ??= SystemFor();
			set => _defaultSystem = value;
		}

		private static UnitSystem? _defaultSystem;

		/// <summary>Unit system of a language tag: metric unless its region measures in the imperial system.</summary>
		public static UnitSystem SystemFor(string language = null) {
			if (string.IsNullOrEmpty(language))
				try {
					return RegionInfo.CurrentRegion.IsMetric
						? UnitSystem.Metric
						: UnitSystem.Imperial;
				} catch (Exception) {
					// Not exposed by every runtime (invariant globalization, stripped IL2CPP): use the tag below.
				}

			foreach (var tag in Chain(language))
				try {
					return new RegionInfo(tag).IsMetric
						? UnitSystem.Metric
						: UnitSystem.Imperial;
				} catch (Exception) {
					// A neutral tag ("fr") carries no region: the next one of the chain is tried.
				}

			return UnitSystem.Metric;
		}

		/// <summary>Language of the caller, or <see cref="DefaultLanguage"/> when none is given.</summary>
		public static string Resolve(string language = null)
			=> string.IsNullOrEmpty(language)
				? DefaultLanguage
				: language;

		/// <summary>
		/// Tags a locale is looked up in, from the most specific to the most generic: "fr-CA" gives "fr-CA", "fr",
		/// then <see cref="LanguageManager.FallbackLanguage"/> ("en-US") and its root.
		/// </summary>
		public static List<string> Chain(string language) {
			var chain = new List<string>(4);
			Append(chain, Resolve(language));
			Append(chain, LanguageManager.FallbackLanguage);
			return chain;
		}

		private static void Append(List<string> chain, string language) {
			if (string.IsNullOrEmpty(language) || chain.Contains(language))
				return;

			chain.Add(language);

			var dash = language.IndexOf('-');
			if (dash > 0)
				Append(chain, language[..dash]);
		}

		/// <summary>
		/// Culture of a language tag, used for the separators and the digits: decimal comma and narrow no-break space
		/// groups in French, decimal point and commas in English. Invariant when no tag of the chain is known.
		/// </summary>
		public static CultureInfo Culture(string language = null) {
			foreach (var tag in Chain(language))
				try {
					return CultureInfo.GetCultureInfo(tag);
				} catch (Exception) {
					// Unknown to the runtime: try the next one.
				}

			return CultureInfo.InvariantCulture;
		}

		/// <summary>Number with the separators of the language and at most <paramref name="decimals"/> decimals.</summary>
		public static string FormatNumber(double value, int decimals = 2, string language = null)
			=> value.ToString("N" + Math.Max(0, Math.Min(decimals, 15)), Culture(language));

		/// <summary>Dimension of a unit, to know up front whether two of them convert into each other.</summary>
		public static Dimension DimensionOf(Unit unit)
			=> Get(unit).Dimension;

		/// <summary>Symbol or name of a unit, without any value.</summary>
		public static string Symbol(Unit unit, UnitDisplay display = UnitDisplay.Short, string language = null) {
			var label = LabelOf(Get(unit), language);
			return display == UnitDisplay.Long
				? label.Plural
				: label.Symbol;
		}

		/// <summary>Value converted between two units of the same dimension.</summary>
		/// <exception cref="ArgumentException">The two units measure different dimensions.</exception>
		public static double Convert(double value, Unit from, Unit to) {
			var source = Get(from);
			var target = Get(to);

			if (source.Dimension != target.Dimension)
				throw new ArgumentException($"Cannot convert {from} ({source.Dimension}) into {to} ({target.Dimension}).");

			return (value + source.Offset) * source.Factor / target.Factor - target.Offset;
		}

		/// <summary>
		/// Value and unit written for a language, e.g. "1,5 km" ("fr"), "1.5 km" ("en"), "1,5 ko" ("fr", data).
		/// The number of decimals follows the magnitude unless the caller forces one.
		/// </summary>
		public static string Format(double value, Unit unit, UnitDisplay display = UnitDisplay.Short, string language = null, int? decimals = null) {
			var label = LabelOf(Get(unit), language);
			var text = display == UnitDisplay.Long
				? Math.Abs(Math.Abs(value) - 1) < 1e-9
					? label.Singular
					: label.Plural
				: label.Symbol;

			return FormatNumber(value, decimals ?? AutoDecimals(value), language) + "\u00A0" + text;
		}

		/// <summary>Byte count scaled to its largest binary multiple, e.g. "1.2 MB" ("en") or "1,2 Mo" ("fr").</summary>
		public static string FormatBytes(long bytes, int? decimals = null, string language = null) {
			var value = (double)bytes;
			var magnitude = Math.Abs(value);
			var index = 0;

			while (magnitude >= 1024 && index < _byteUnits.Length - 1) {
				value /= 1024;
				magnitude /= 1024;
				index++;
			}

			return Format(
				value,
				_byteUnits[index],
				UnitDisplay.Short,
				language,
				decimals ?? (magnitude >= 100 ? 0 : 1)
			);
		}

		/// <summary>Length in the unit system of the region: mm, cm, m, km, or in, ft, mi.</summary>
		public static string FormatDistance(double meters, string language = null, UnitSystem? system = null) {
			if ((system ?? DefaultSystem) == UnitSystem.Metric) {
				if (Magnitude(meters, Unit.Meter, Unit.Millimeter) < 10)
					return FormatFrom(meters, Unit.Meter, Unit.Millimeter, language);
				if (Magnitude(meters, Unit.Meter, Unit.Centimeter) < 100)
					return FormatFrom(meters, Unit.Meter, Unit.Centimeter, language);
				if (Magnitude(meters, Unit.Meter, Unit.Meter) < 1000)
					return FormatFrom(meters, Unit.Meter, Unit.Meter, language);
				return FormatFrom(meters, Unit.Meter, Unit.Kilometer, language);
			}

			if (Magnitude(meters, Unit.Meter, Unit.Inch) < 12)
				return FormatFrom(meters, Unit.Meter, Unit.Inch, language);
			if (Magnitude(meters, Unit.Meter, Unit.Foot) < 528)
				return FormatFrom(meters, Unit.Meter, Unit.Foot, language);
			return FormatFrom(meters, Unit.Meter, Unit.Mile, language);
		}

		/// <summary>Mass in the unit system of the region: g, kg, t, or lb.</summary>
		public static string FormatMass(double kilograms, string language = null, UnitSystem? system = null) {
			if ((system ?? DefaultSystem) != UnitSystem.Metric)
				return FormatFrom(kilograms, Unit.Kilogram, Unit.Pound, language);

			if (Magnitude(kilograms, Unit.Kilogram, Unit.Gram) < 1000)
				return FormatFrom(kilograms, Unit.Kilogram, Unit.Gram, language);
			if (Magnitude(kilograms, Unit.Kilogram, Unit.Kilogram) < 1000)
				return FormatFrom(kilograms, Unit.Kilogram, Unit.Kilogram, language);
			return FormatFrom(kilograms, Unit.Kilogram, Unit.Tonne, language);
		}

		/// <summary>Volume in the unit system of the region: mL, L, or fl oz, gal.</summary>
		public static string FormatVolume(double liters, string language = null, UnitSystem? system = null) {
			if ((system ?? DefaultSystem) == UnitSystem.Metric) {
				if (Magnitude(liters, Unit.Liter, Unit.Milliliter) < 1000)
					return FormatFrom(liters, Unit.Liter, Unit.Milliliter, language);
				return FormatFrom(liters, Unit.Liter, Unit.Liter, language);
			}

			if (Magnitude(liters, Unit.Liter, Unit.FluidOunce) < 128)
				return FormatFrom(liters, Unit.Liter, Unit.FluidOunce, language);
			return FormatFrom(liters, Unit.Liter, Unit.Gallon, language);
		}

		/// <summary>Speed in the unit system of the region: km/h or mph.</summary>
		public static string FormatSpeed(double metersPerSecond, string language = null, UnitSystem? system = null)
			=> (system ?? DefaultSystem) == UnitSystem.Metric
				? FormatFrom(metersPerSecond, Unit.MeterPerSecond, Unit.KilometerPerHour, language)
				: FormatFrom(metersPerSecond, Unit.MeterPerSecond, Unit.MilePerHour, language);

		/// <summary>Temperature in the unit system of the region: °C or °F.</summary>
		public static string FormatTemperature(double celsius, string language = null, UnitSystem? system = null)
			=> (system ?? DefaultSystem) == UnitSystem.Metric
				? Format(celsius, Unit.Celsius, UnitDisplay.Short, language)
				: FormatFrom(celsius, Unit.Celsius, Unit.Fahrenheit, language);

		/// <summary>Resolution written the way a screen is sold: "720p", "1440p", "4K", "8K".</summary>
		public static string FormatResolution(int width, int height)
			=> height >= 2160 && width % 960 == 0
				? width / 960 + "K"
				: height + "p";

		/// <summary>Angle in degrees, e.g. "60°" ("en") or "12,5°" ("fr").</summary>
		public static string FormatDegrees(double degrees, int? decimals = null, string language = null)
			=> FormatNumber(degrees, decimals ?? AutoDecimals(degrees), language) + "°";

		/// <summary>
		/// Value of a slider written with the digits its step reaches: no decimal for a step of 1, one for 0.1, two
		/// for 0.01.
		/// </summary>
		public static string FormatStep(double value, double step, string language = null)
			=> FormatNumber(value, DecimalsOf(step), language);

		private static int DecimalsOf(double step) {
			var magnitude = Math.Abs(step);

			return magnitude >= 1
				? 0
				: magnitude >= 0.1
					? 1
					: 2;
		}

		private static string FormatFrom(double value, Unit from, Unit to, string language)
			=> Format(Convert(value, from, to), to, UnitDisplay.Short, language);

		private static double Magnitude(double value, Unit from, Unit to)
			=> Math.Abs(Convert(value, from, to));

		private static int AutoDecimals(double value) {
			var magnitude = Math.Abs(value);
			return magnitude >= 100
				? 0
				: magnitude >= 10
					? 1
					: 2;
		}

		private static readonly Unit[] _byteUnits = {
			Unit.Byte,
			Unit.Kilobyte,
			Unit.Megabyte,
			Unit.Gigabyte,
			Unit.Terabyte,
			Unit.Petabyte,
		};

		/// <summary>A unit written for a language: symbol plus the singular and the plural of its name.</summary>
		private readonly struct Label {
			public readonly string Symbol;
			public readonly string Singular;
			public readonly string Plural;

			public Label(string symbol, string singular, string plural) {
				Symbol = symbol;
				Singular = singular;
				Plural = plural;
			}
		}

		private sealed class Definition {
			public Dimension Dimension;
			public double Factor;
			public double Offset;
			public Label Neutral;
			public Dictionary<string, Label> Localized;
		}

		private static Label LabelOf(Definition definition, string language) {
			if (definition.Localized != null)
				foreach (var tag in Chain(language))
					if (definition.Localized.TryGetValue(tag, out var label))
						return label;

			return definition.Neutral;
		}

		private static Definition Get(Unit unit) {
			if (_definitions.TryGetValue(unit, out var definition))
				return definition;

			throw new ArgumentOutOfRangeException(nameof(unit), unit, "No definition for this unit.");
		}

		private static readonly Dictionary<Unit, Definition> _definitions = Build();

		private static Dictionary<Unit, Definition> Build() {
			var units = new Dictionary<Unit, Definition>((int)Unit.Petabyte + 1);

			void Add(Unit unit, Dimension dimension, double factor, double offset, Label neutral, (string Language, Label Label)[] localized) {
				var labels = localized.Length == 0
					? null
					: new Dictionary<string, Label>(localized.Length);

				foreach (var (language, label) in localized)
					labels[language] = label;

				units[unit] = new Definition {
					Dimension = dimension,
					Factor = factor,
					Offset = offset,
					Neutral = neutral,
					Localized = labels,
				};
			}

			void Length(Unit unit, double factor, Label neutral, params (string, Label)[] localized)
				=> Add(unit, Dimension.Length, factor, 0, neutral, localized);

			void Mass(Unit unit, double factor, Label neutral, params (string, Label)[] localized)
				=> Add(unit, Dimension.Mass, factor, 0, neutral, localized);

			void Volume(Unit unit, double factor, Label neutral, params (string, Label)[] localized)
				=> Add(unit, Dimension.Volume, factor, 0, neutral, localized);

			void Speed(Unit unit, double factor, Label neutral, params (string, Label)[] localized)
				=> Add(unit, Dimension.Speed, factor, 0, neutral, localized);

			void Temperature(Unit unit, double factor, double offset, Label neutral, params (string, Label)[] localized)
				=> Add(unit, Dimension.Temperature, factor, offset, neutral, localized);

			void Data(Unit unit, double factor, Label neutral, params (string, Label)[] localized)
				=> Add(unit, Dimension.Data, factor, 0, neutral, localized);

			Length(
				Unit.Millimeter,
				0.001,
				new Label("mm", "millimeter", "millimeters"),
				("fr", new Label("mm", "millimètre", "millimètres"))
			);
			Length(
				Unit.Centimeter,
				0.01,
				new Label("cm", "centimeter", "centimeters"),
				("fr", new Label("cm", "centimètre", "centimètres"))
			);
			Length(
				Unit.Meter,
				1,
				new Label("m", "meter", "meters"),
				("fr", new Label("m", "mètre", "mètres"))
			);
			Length(
				Unit.Kilometer,
				1000,
				new Label("km", "kilometer", "kilometers"),
				("fr", new Label("km", "kilomètre", "kilomètres"))
			);
			Length(
				Unit.Inch,
				0.0254,
				new Label("in", "inch", "inches"),
				("fr", new Label("po", "pouce", "pouces"))
			);
			Length(
				Unit.Foot,
				0.3048,
				new Label("ft", "foot", "feet"),
				("fr", new Label("pi", "pied", "pieds"))
			);
			Length(
				Unit.Yard,
				0.9144,
				new Label("yd", "yard", "yards"),
				("fr", new Label("yd", "yard", "yards"))
			);
			Length(
				Unit.Mile,
				1609.344,
				new Label("mi", "mile", "miles"),
				("fr", new Label("mi", "mile", "miles"))
			);
			Length(
				Unit.NauticalMile,
				1852,
				new Label("nmi", "nautical mile", "nautical miles"),
				("fr", new Label("nmi", "mille marin", "milles marins"))
			);

			Mass(
				Unit.Gram,
				1,
				new Label("g", "gram", "grams"),
				("fr", new Label("g", "gramme", "grammes"))
			);
			Mass(
				Unit.Kilogram,
				1000,
				new Label("kg", "kilogram", "kilograms"),
				("fr", new Label("kg", "kilogramme", "kilogrammes"))
			);
			Mass(
				Unit.Tonne,
				1e6,
				new Label("t", "tonne", "tonnes"),
				("fr", new Label("t", "tonne", "tonnes"))
			);
			Mass(
				Unit.Ounce,
				28.349523125,
				new Label("oz", "ounce", "ounces"),
				("fr", new Label("oz", "once", "onces"))
			);
			Mass(
				Unit.Pound,
				453.59237,
				new Label("lb", "pound", "pounds"),
				("fr", new Label("lb", "livre", "livres"))
			);
			Mass(
				Unit.Stone,
				6350.29318,
				new Label("st", "stone", "stone"),
				("fr", new Label("st", "stone", "stones"))
			);

			Volume(
				Unit.Milliliter,
				0.001,
				new Label("mL", "milliliter", "milliliters"),
				("fr", new Label("mL", "millilitre", "millilitres"))
			);
			Volume(
				Unit.Liter,
				1,
				new Label("L", "liter", "liters"),
				("fr", new Label("L", "litre", "litres"))
			);
			Volume(
				Unit.FluidOunce,
				0.0295735295625,
				new Label("fl oz", "fluid ounce", "fluid ounces"),
				("fr", new Label("oz liq", "once liquide", "onces liquides"))
			);
			Volume(
				Unit.Cup,
				0.2365882365,
				new Label("cup", "cup", "cups"),
				("fr", new Label("tasse", "tasse", "tasses"))
			);
			Volume(
				Unit.Pint,
				0.473176473,
				new Label("pt", "pint", "pints"),
				("fr", new Label("pt", "pinte", "pintes"))
			);
			Volume(
				Unit.Quart,
				0.946352946,
				new Label("qt", "quart", "quarts"),
				("fr", new Label("qt", "quart", "quarts"))
			);
			Volume(
				Unit.Gallon,
				3.785411784,
				new Label("gal", "gallon", "gallons"),
				("fr", new Label("gal", "gallon", "gallons"))
			);

			Speed(
				Unit.MeterPerSecond,
				1,
				new Label("m/s", "meter per second", "meters per second"),
				("fr", new Label("m/s", "mètre par seconde", "mètres par seconde"))
			);
			Speed(
				Unit.KilometerPerHour,
				1 / 3.6,
				new Label("km/h", "kilometer per hour", "kilometers per hour"),
				("fr", new Label("km/h", "kilomètre par heure", "kilomètres par heure"))
			);
			Speed(
				Unit.MilePerHour,
				0.44704,
				new Label("mph", "mile per hour", "miles per hour"),
				("fr", new Label("mph", "mile par heure", "miles par heure"))
			);
			Speed(
				Unit.Knot,
				0.514444444444444,
				new Label("kn", "knot", "knots"),
				("fr", new Label("nd", "nœud", "nœuds"))
			);

			Temperature(
				Unit.Celsius,
				1,
				0,
				new Label("°C", "degree Celsius", "degrees Celsius"),
				("fr", new Label("°C", "degré Celsius", "degrés Celsius"))
			);
			Temperature(
				Unit.Fahrenheit,
				5d / 9,
				-32,
				new Label("°F", "degree Fahrenheit", "degrees Fahrenheit"),
				("fr", new Label("°F", "degré Fahrenheit", "degrés Fahrenheit"))
			);
			Temperature(
				Unit.Kelvin,
				1,
				-273.15,
				new Label("K", "kelvin", "kelvin"),
				("fr", new Label("K", "kelvin", "kelvins"))
			);

			Data(
				Unit.Byte,
				1,
				new Label("B", "byte", "bytes"),
				("fr", new Label("o", "octet", "octets"))
			);
			Data(
				Unit.Kilobyte,
				1024,
				new Label("KB", "kilobyte", "kilobytes"),
				("fr", new Label("ko", "kilooctet", "kilooctets"))
			);
			Data(
				Unit.Megabyte,
				1024d * 1024,
				new Label("MB", "megabyte", "megabytes"),
				("fr", new Label("Mo", "mégaoctet", "mégaoctets"))
			);
			Data(
				Unit.Gigabyte,
				1024d * 1024 * 1024,
				new Label("GB", "gigabyte", "gigabytes"),
				("fr", new Label("Go", "gigaoctet", "gigaoctets"))
			);
			Data(
				Unit.Terabyte,
				1024d * 1024 * 1024 * 1024,
				new Label("TB", "terabyte", "terabytes"),
				("fr", new Label("To", "téraoctet", "téraoctets"))
			);
			Data(
				Unit.Petabyte,
				1024d * 1024 * 1024 * 1024 * 1024,
				new Label("PB", "petabyte", "petabytes"),
				("fr", new Label("Po", "pétaoctet", "pétaoctets"))
			);

			return units;
		}
	}
}
