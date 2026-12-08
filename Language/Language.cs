namespace Nox.CCK.Language {
	public readonly struct Language {
		private readonly string   _key;
		private readonly object[] _arguments;

		public Language(string key, params object[] arguments) {
			_key       = key;
			_arguments = arguments;
		}

		public static Language Literal(string value)
			=> new("value", value);

		public string Key
			=> _key;

		public object[] Arguments
			=> _arguments;

		public bool IsEmpty
			=> string.IsNullOrEmpty(_key);

		public string Resolve()
			=> string.IsNullOrEmpty(_key)
				? string.Empty
				: _arguments == null || _arguments.Length == 0
					? LanguageManager.Get(_key)
					: LanguageManager.Get(_key, _arguments);

		public override string ToString()
			=> Resolve();

		public static implicit operator string(Language value)
			=> value.Resolve();

		public static implicit operator Language(string key)
			=> new(key);
	}
}
