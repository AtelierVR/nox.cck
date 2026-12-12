namespace Nox.CCK.Theme {
	public static class UiDensity {
		public const float BASE = 4f;

		public static float Ppu
			=> ThemeManager.GetStyle("number/ppum", BASE) is float value && value > 0f
				? value
				: BASE;

		public static float Multiplier
			=> Factor(Ppu);

		public static float Factor(float ppum)
			=> ppum > 0f
				? ppum / BASE
				: 1f;

		public static float For(float ppu)
			=> ppu * Multiplier;
	}
}
