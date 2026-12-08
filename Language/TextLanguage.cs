using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Nox.CCK.Language {
	public class TextLanguage : MonoBehaviour {
		public string key;
		public string[] arguments;

		private string text
			=> LanguageManager.Get(key, arguments);

		private TMP_Text _tmp;
		private Text _text;
		private string _applied;

		private void Awake()
			=> CacheTarget();

		private void Start() {
			LanguageManager.OnLanguageChanged.AddListener(OnUpdateText);
			UpdateText();
		}

		private void OnDestroy()
			=> LanguageManager.OnLanguageChanged.RemoveListener(OnUpdateText);


		private void OnValidate() {
			CacheTarget();
			UpdateText();
		}

		private void OnUpdateText(string lang)
			=> UpdateText();

		/// <summary>
		/// Resolves the target text component once. <c>GetComponent</c> on an absent type builds an
		/// error message in the Editor (a string allocation on every call), and this runs on the hot
		/// path of every animated text.
		/// </summary>
		private void CacheTarget() {
			_tmp = GetComponent<TextMeshProUGUI>();
			_text = _tmp == null
				? GetComponent<Text>()
				: null;
			_applied = null;
		}

		public void UpdateText() {
			if (_tmp == null && _text == null)
				CacheTarget();

			var value = text;

			if (value == _applied)
				return;

			_applied = value;

			if (_tmp != null)
				_tmp.text = value;
			else if (_text != null)
				_text.text = value;
		}

		public void UpdateText(string[] args) {
			arguments = args;
			UpdateText();
		}

		public void UpdateText(string k, string[] args = null) {
			key = k;
			if (args != null)
				arguments = args;
			UpdateText();
		}
	}
}
