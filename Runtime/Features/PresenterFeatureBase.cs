using UnityEngine;

namespace GameLovers.UiService
{
	/// <summary>
	/// A component that receives presenter lifecycle callbacks. Implement <see cref="ITransitionFeature"/>
	/// to supply tasks that the presenter awaits during transitions.
	/// </summary>
	public abstract class PresenterFeatureBase : MonoBehaviour
	{
		/// <summary>
		/// The presenter that owns this feature
		/// </summary>
		protected UiPresenter Presenter { get; private set; }

		/// <summary>
		/// Called during presenter initialization. Call the base method to set <see cref="Presenter"/>.
		/// </summary>
		/// <param name="presenter">The presenter that owns this feature</param>
		public virtual void OnPresenterInitialized(UiPresenter presenter)
		{
			Presenter = presenter;
		}

		/// <summary>
		/// Called before the presenter activates its GameObject.
		/// </summary>
		public virtual void OnPresenterOpening() { }

		/// <summary>
		/// Called after activation and before the presenter waits for open transitions.
		/// </summary>
		public virtual void OnPresenterOpened() { }

		/// <summary>
		/// Called at the start of closing, before the presenter's close callback.
		/// </summary>
		public virtual void OnPresenterClosing() { }

		/// <summary>
		/// Called after the presenter's close callback, before it awaits close transitions and deactivates its GameObject.
		/// </summary>
		public virtual void OnPresenterClosed() { }
	}
}

