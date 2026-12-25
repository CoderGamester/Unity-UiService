namespace GameLovers.UiService
{
	/// <summary>
	/// Identifies the hierarchy location used to instantiate a presenter.
	/// </summary>
	public enum UiPlacementSpace
	{
		/// <summary>Uses the service-owned screen hierarchy.</summary>
		ScreenRoot = 0,

		/// <summary>Uses the service-owned world hierarchy.</summary>
		WorldRoot = 1,

		/// <summary>Requires a caller-supplied target and is unavailable for UI sets.</summary>
		FollowTarget = 2
	}
}
