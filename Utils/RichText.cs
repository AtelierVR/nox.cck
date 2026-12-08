using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Nox.CCK.Language;

namespace Nox.CCK.Utils {
	public static class RichText {
		/// <summary>
		/// Convertit le texte Markdown en RichText TextMeshPro et l'applique au composant
		/// </summary>
		public static void SetMarkdown(this TMPro.TextMeshProUGUI text, string markdown)
			=> text.text = MarkdownToRichText(markdown);

		public static void SetMarkdown(this TextLanguage text, string markdown)
			=> text.UpdateText("value", new[] { MarkdownToRichText(markdown) });

		/// <summary>
		/// Convertit du Markdown en format RichText compatible avec TextMeshPro
		/// </summary>
		/// <param name="markdown">Le texte Markdown à convertir</param>
		/// <returns>Le texte au format RichText TextMeshPro</returns>
		public static string MarkdownToRichText(string markdown) {
			if (string.IsNullOrEmpty(markdown))
				return string.Empty;

			var result = new StringBuilder(markdown.Replace("\r\n", "\n"));

			// Blocs de code multilignes (```lang\ncode\n```) - À traiter en PREMIER pour éviter les conflits
			result = ConvertPattern(result, @"```(?:[a-zA-Z#+-]+\r?\n)?([\s\S]*?)```", "<color=#A0A0A0>$1</color>", RegexOptions.Singleline);

			// Tables: each row is laid out with absolute positions, the only way a text can align columns
			result = new StringBuilder(ConvertTables(result.ToString()));

			// Code inline (`code`)
			result = ConvertPattern(result, @"`([^`\n]+?)`", "<color=#A0A0A0>$1</color>");

			// Titres (# ## ###) - Avant les couleurs pour éviter confusion avec #RRGGBB
			result = ConvertHeaders(result);

			// Gras + Italique (***texte*** ou ___texte___) - Avant gras et italique simples
			result = ConvertPattern(result, @"\*\*\*(.+?)\*\*\*", "<b><i>$1</i></b>");
			result = ConvertPattern(result, @"___(.+?)___", "<b><i>$1</i></b>");

			// Gras (**texte** ou __texte__)
			result = ConvertPattern(result, @"\*\*(.+?)\*\*", "<b>$1</b>");
			result = ConvertPattern(result, @"__(.+?)__", "<b>$1</b>");

			// Italique (*texte* ou _texte_)
			result = ConvertPattern(result, @"\*([^\*\n]+?)\*", "<i>$1</i>");
			result = ConvertPattern(result, @"(?<!_)_([^_\n]+?)_(?!_)", "<i>$1</i>");

			// Barré (~~texte~~)
			result = ConvertPattern(result, @"~~(.+?)~~", "<s>$1</s>");

			// Images ![alt](url): in a sentence the alternative text takes the place of the picture
			result = ConvertPattern(result, @"!\[(.*?)\]\((.+?)\)", "$1");

			result = ConvertPattern(result, @"\[(.+?)\]\((.+?)\)", "<link=$2>$1</link>");

			// Blockquotes (> texte) - Accepte > avec ou sans espace
			result = ConvertPattern(result, @"^>\s*(.+)$", "<color=#808080>▌ <i>$1</i></color>", RegexOptions.Multiline);

			// Couleurs (#RRGGBB texte) - En dernier et uniquement si pas dans une balise existante
			result = ConvertPattern(result, @"(?<!mark=)(?<!color=)#([0-9A-Fa-f]{6})(?!>)\s+(.+?)(?=\n|$)", "<color=#$1>$2</color>");

			return result.ToString();
		}

		/// <summary>Kind of block a Markdown document is made of.</summary>
		public enum MarkdownBlockKind {
			Text,
			Rule,
			Image,
			Table
		}

		/// <summary>One block of a Markdown document: its kind, and its text, its image address or its table rows.</summary>
		public readonly struct MarkdownBlock {
			public readonly MarkdownBlockKind Kind;
			public readonly string Value;
			public readonly string[][] Rows;

			public MarkdownBlock(MarkdownBlockKind kind, string value) : this(kind, value, null) { }

			public MarkdownBlock(string[][] rows) {
				Kind = MarkdownBlockKind.Table;
				Value = null;
				Rows = rows;
			}

			private MarkdownBlock(MarkdownBlockKind kind, string value, string[][] rows) {
				Kind = kind;
				Value = value;
				Rows = rows;
			}
		}

		private static readonly Regex _rule = new(@"^ {0,3}(?:-{3,}|\*{3,}|_{3,})\s*$", RegexOptions.Compiled);
		private static readonly Regex _image_line = new(@"^\s*!\[[^\]]*\]\((\S+?)\)\s*$", RegexOptions.Compiled);

		/// <summary>
		/// The blocks of a document, in order: its front matter (the YAML header a published document carries) is
		/// dropped, the rules that separate its sections become blocks of their own, and a picture on a line of its
		/// own is kept as an image instead of being folded into the text.
		/// </summary>
		public static List<MarkdownBlock> Blocks(string markdown) {
			var blocks = new List<MarkdownBlock>();

			if (string.IsNullOrEmpty(markdown))
				return blocks;

			var text = StripFrontMatter(markdown.Replace("\r\n", "\n"));
			var buffer = new List<string>();
			var lines = text.Split('\n');

			void Flush() {
				if (buffer.Count == 0)
					return;

				var section = string.Join("\n", buffer).Trim();
				buffer.Clear();

				if (section.Length > 0)
					blocks.Add(new MarkdownBlock(MarkdownBlockKind.Text, section));
			}

			for (var index = 0; index < lines.Length; index++) {
				var line = lines[index];

				if (_rule.IsMatch(line)) {
					Flush();
					blocks.Add(new MarkdownBlock(MarkdownBlockKind.Rule, null));
					continue;
				}

				if (index + 1 < lines.Length && IsTableRow(line) && IsTableRule(lines[index + 1])) {
					var rows = new List<string[]> { SplitRow(line) };

					index += 2;

					while (index < lines.Length && IsTableRow(lines[index])) {
						rows.Add(SplitRow(lines[index]));
						index++;
					}

					index--;

					Flush();
					blocks.Add(new MarkdownBlock(rows.ToArray()));
					continue;
				}

				var image = _image_line.Match(line);

				if (image.Success) {
					Flush();
					blocks.Add(new MarkdownBlock(MarkdownBlockKind.Image, image.Groups[1].Value));
					continue;
				}

				buffer.Add(line);
			}

			Flush();

			return blocks;
		}

		private static string StripFrontMatter(string text) {
			var trimmed = text.Trim();

			if (!trimmed.StartsWith("---", StringComparison.Ordinal))
				return trimmed;

			var close = trimmed.IndexOf("\n---", 3, StringComparison.Ordinal);

			if (close < 0)
				return trimmed;

			var end = trimmed.IndexOf('\n', close + 1);

			return end >= 0 ? trimmed[(end + 1)..].Trim() : string.Empty;
		}

		/// <summary>
		/// Lays the rows of a table out with the absolute position tag of TextMeshPro: the columns are placed on the
		/// width of the label, in proportion of the longest cell of each one, and the header is drawn in bold.
		/// </summary>
		private static string ConvertTables(string text) {
			if (text.IndexOf('|') < 0)
				return text;

			var lines = text.Split('\n');
			var output = new StringBuilder(text.Length);
			var index = 0;

			while (index < lines.Length) {
				if (index + 1 < lines.Length && IsTableRow(lines[index]) && IsTableRule(lines[index + 1])) {
					var rows = new List<string[]> { SplitRow(lines[index]) };
					index += 2;

					while (index < lines.Length && IsTableRow(lines[index])) {
						rows.Add(SplitRow(lines[index]));
						index++;
					}

					AppendTable(output, rows);
					continue;
				}

				output.Append(lines[index]);

				if (index < lines.Length - 1)
					output.Append('\n');

				index++;
			}

			return output.ToString();
		}

		private static void AppendTable(StringBuilder output, List<string[]> rows) {
			var columns = 0;

			foreach (var row in rows) {
				if (row.Length > columns)
					columns = row.Length;
			}

			var widths = new int[columns];

			for (var column = 0; column < columns; column++) {
				foreach (var row in rows) {
					if (column < row.Length && row[column].Length > widths[column])
						widths[column] = row[column].Length;
				}
			}

			var total = 0f;

			for (var column = 0; column < columns; column++)
				total += Math.Max(1, widths[column]);

			var starts = new int[columns];
			var running = 0f;

			for (var column = 0; column < columns; column++) {
				starts[column] = (int)Math.Round(running);
				running += Math.Max(1, widths[column]) * 100f / total;
			}

			for (var line = 0; line < rows.Count; line++) {
				var row = rows[line];

				for (var column = 0; column < columns; column++) {
					var cell = column < row.Length ? row[column] : string.Empty;

					output.Append("<pos=").Append(starts[column]).Append("%>");
					output.Append(line == 0 ? "<b>" + cell + "</b>" : cell);
				}

				output.Append('\n');
			}

			output.Append('\n');
		}

		private static bool IsTableRow(string line) {
			var trimmed = line.Trim();

			return trimmed.Length > 1 && trimmed.IndexOf('|') >= 0;
		}

		private static bool IsTableRule(string line) {
			var trimmed = line.Trim();

			if (trimmed.Length == 0 || trimmed.IndexOf('-') < 0)
				return false;

			foreach (var character in trimmed) {
				if (character != '|' && character != '-' && character != ':' && character != ' ')
					return false;
			}

			return true;
		}

		private static string[] SplitRow(string line) {
			var cells = line.Trim().Trim('|').Split('|');

			for (var index = 0; index < cells.Length; index++)
				cells[index] = cells[index].Trim();

			return cells;
		}

		private static StringBuilder ConvertHeaders(StringBuilder text) {
			// H1 (# Titre)
			text = ConvertPattern(text, @"^#\s+(.+)$", "<size=200%><b>$1</b></size>", RegexOptions.Multiline);

			// H2 (## Titre)
			text = ConvertPattern(text, @"^##\s+(.+)$", "<size=175%><b>$1</b></size>", RegexOptions.Multiline);

			// H3 (### Titre)
			text = ConvertPattern(text, @"^###\s+(.+)$", "<size=150%><b>$1</b></size>", RegexOptions.Multiline);

			// H4 (#### Titre)
			text = ConvertPattern(text, @"^####\s+(.+)$", "<size=125%><b>$1</b></size>", RegexOptions.Multiline);

			return text;
		}

		private static StringBuilder ConvertPattern(StringBuilder text, string pattern, string replacement, RegexOptions options = RegexOptions.None) {
			var result = Regex.Replace(text.ToString(), pattern, replacement, options);
			text.Clear();
			text.Append(result);
			return text;
		}
	}
}
