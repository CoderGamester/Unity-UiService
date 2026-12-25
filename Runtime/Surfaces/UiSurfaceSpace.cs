namespace GameLovers.UiService
{
	/// <summary>
	/// Identifies the render space occupied by a UI surface.
	/// </summary>
	public enum UiSurfaceSpace
	{
		/// <summary>Composites over camera output.</summary>
		ScreenOverlay = 0,

		/// <summary>Renders through a screen-space camera.</summary>
		ScreenCamera = 1,

		World = 2
	}
}
