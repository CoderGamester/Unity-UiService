using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;

// ReSharper disable CheckNamespace

namespace GameLovers.UiService
{
	/// <summary>
	/// Represents a UI presenter instance with its type, address and presenter reference
	/// </summary>
	public readonly struct UiInstance
	{
		/// <summary>
		/// The type of the UI presenter
		/// </summary>
		public readonly Type Type;
		
		/// <summary>
		/// The instance address (empty string for default/singleton instances)
		/// </summary>
		public readonly string Address;
		
		/// <summary>
		/// The UI presenter reference
		/// </summary>
		public readonly UiPresenter Presenter;

		public UiInstance(Type type, string address, UiPresenter presenter)
		{
			Type = type;
			Address = address;
			Presenter = presenter;
		}
	}

	/// <summary>
	/// Manages UI presenters by type and instance address. Applies each presenter's configured layer
	/// as the order on its resolved UI surface.
	/// </summary>
	public interface IUiService
	{
		
		/// <summary>
		/// Gets the live, read-only view of instances tracked as open by the service.
		/// A presenter can remain visible during its closing transition after removal from this list.
		/// </summary>
		IReadOnlyList<UiInstanceId> VisiblePresenters { get; }

		/// <summary>
		/// Gets the live, read-only view of configured UI sets keyed by set ID.
		/// </summary>
		IReadOnlyDictionary<int, UiSetConfig> UiSets { get; }

		/// <summary>
		/// Returns a snapshot of the presenter instances currently loaded by the service.
		/// </summary>
		List<UiInstance> GetLoadedPresenters();

		/// <summary>
		/// Requests the UI of given type <typeparamref name="T"/>
		/// </summary>
		/// <exception cref="KeyNotFoundException">
		/// Thrown if the service does NOT contain an <see cref="UiPresenter"/> of the given <typeparamref name="T"/>
		/// </exception>
		/// <typeparam name="T">The type of UI presenter requested.</typeparam>
		/// <returns>The UI of type <typeparamref name="T"/> requested</returns>
		T GetUi<T>() where T : UiPresenter;

		/// <summary>
		/// Returns whether the resolved instance of <typeparamref name="T"/> is tracked as open.
		/// </summary>
		bool IsVisible<T>() where T : UiPresenter;

		/// <summary>
		/// Adds a UI configuration to the service.
		/// </summary>
		/// <param name="config">The UI configuration to add.</param>
		void AddUiConfig(UiConfig config);

		/// <summary>
		/// Adds a UI set configuration to the service.
		/// </summary>
		/// <param name="uiSet">The UI set configuration to add.</param>
		void AddUiSet(UiSetConfig uiSet);

		/// <summary>
		/// Adds a UI presenter to the service and includes it in the specified layer.
		/// If <paramref name="openAfter"/> is true, the UI presenter will be opened after being added to the service.
		/// </summary>
		/// <typeparam name="T">The type of UI presenter to add.</typeparam>
		/// <param name="ui">The UI presenter to add.</param>
		/// <param name="layer">The layer to include the UI presenter in.</param>
		/// <param name="openAfter">Whether to open the UI presenter after adding it to the service.</param>
		void AddUi<T>(T ui, int layer, bool openAfter = false) where T : UiPresenter;

		/// <summary>
		/// Removes the UI of the specified type from the service without unloading it.
		/// </summary>
		/// <typeparam name="T">The type of UI to remove.</typeparam>
		/// <returns>True if the UI was removed, false otherwise.</returns>
		bool RemoveUi<T>() where T : UiPresenter;

		/// <summary>
		/// Removes the specified UI presenter from the service without unloading it.
		/// </summary>
		/// <typeparam name="T">The type of UI presenter to remove.</typeparam>
		/// <param name="uiPresenter">The UI presenter to remove.</param>
		/// <returns>True if the UI presenter was removed, false otherwise.</returns>
		bool RemoveUi<T>(T uiPresenter) where T : UiPresenter;

		/// <summary>
		/// Removes the UI of the specified type from the service without unloading it.
		/// </summary>
		/// <param name="type">The type of UI to remove.</param>
		/// <returns>True if the UI was removed, false otherwise.</returns>
		bool RemoveUi(Type type);

		/// <summary>
		/// Removes and returns all UI presenters from the specified UI set that are still present in the service.
		/// </summary>
		/// <param name="setId">The ID of the UI set to remove from.</param>
		/// <returns>A list of removed UI presenters.</returns>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI set with the specified ID.</exception>
		List<UiPresenter> RemoveUiSet(int setId);

		/// <summary>
		/// Loads the presenter at its configured address. A previously loaded presenter is returned unchanged.
		/// </summary>
		/// <typeparam name="T">The type of UI to load.</typeparam>
		/// <param name="openAfter">Whether to open a newly loaded presenter.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>A task that completes with the loaded UI.</returns>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI configuration for the specified type.</exception>
		UniTask<T> LoadUiAsync<T>(bool openAfter = false, CancellationToken cancellationToken = default) where T : UiPresenter;

		/// <summary>
		/// Loads the presenter at its configured address. A previously loaded presenter is returned unchanged.
		/// </summary>
		/// <param name="type">The type of UI to load.</param>
		/// <param name="openAfter">Whether to open a newly loaded presenter.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>A task that completes with the loaded UI.</returns>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI configuration for the specified type.</exception>
		UniTask<UiPresenter> LoadUiAsync(Type type, bool openAfter = false, CancellationToken cancellationToken = default);

		/// <summary>
		/// Starts a load for each set entry that is not already loaded.
		/// </summary>
		/// <returns>Load tasks in set order. An unknown set returns an empty list.</returns>
		IList<UniTask<UiPresenter>> LoadUiSetAsync(int setId);

		/// <summary>
		/// Unloads the UI of the specified type.
		/// </summary>
		/// <typeparam name="T">The type of UI to unload.</typeparam>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI of the specified type.</exception>
		void UnloadUi<T>() where T : UiPresenter;

		/// <summary>
		/// Unloads the specified UI presenter.
		/// </summary>
		/// <typeparam name="T">The type of UI presenter to unload.</typeparam>
		/// <param name="uiPresenter">The UI presenter to unload.</param>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain the specified UI presenter.</exception>
		void UnloadUi<T>(T uiPresenter) where T : UiPresenter;

		/// <summary>
		/// Unloads the UI of the specified type.
		/// </summary>
		/// <param name="type">The type of UI to unload.</param>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI of the specified type.</exception>
		void UnloadUi(Type type);

		/// <summary>
		/// Unloads a specific presenter instance of the specified type.
		/// </summary>
		/// <param name="type">The type of UI to unload.</param>
		/// <param name="instanceAddress">The instance address (empty string for default/singleton instances).</param>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI of the specified type and instance address.</exception>
		void UnloadUi(Type type, string instanceAddress);

		/// <summary>
		/// Unloads all UI presenters from the specified UI set.
		/// </summary>
		/// <param name="setId">The ID of the UI set to unload from.</param>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI set with the specified ID.</exception>
		void UnloadUiSet(int setId);

		/// <summary>
		/// Opens the presenter at its configured address, loading it if needed.
		/// </summary>
		/// <typeparam name="T">The type of UI presenter to open.</typeparam>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>The presenter after the open request. Await <see cref="UiPresenter.OpenTransitionTask"/> for the transition.</returns>
		UniTask<T> OpenUiAsync<T>(CancellationToken cancellationToken = default) where T : UiPresenter;

		/// <summary>
		/// Opens the presenter at its configured address, loading it if needed.
		/// </summary>
		/// <param name="type">The type of UI presenter to open.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>The presenter after the open request. Await <see cref="UiPresenter.OpenTransitionTask"/> for the transition.</returns>
		UniTask<UiPresenter> OpenUiAsync(Type type, CancellationToken cancellationToken = default);

		/// <summary>
		/// Opens the presenter at its configured address, loading it if needed and assigning its initial data.
		/// </summary>
		/// <typeparam name="T">The type of UI presenter to open.</typeparam>
		/// <typeparam name="TData">The type of initial data to set.</typeparam>
		/// <param name="initialData">The initial data to set.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>The presenter after the open request. Await <see cref="UiPresenter.OpenTransitionTask"/> for the transition.</returns>
		UniTask<T> OpenUiAsync<T, TData>(TData initialData, CancellationToken cancellationToken = default) 
			where T : class, IUiPresenterData 
			where TData : struct;

		/// <summary>
		/// Opens the presenter at its configured address, loading it if needed and assigning its initial data.
		/// </summary>
		/// <param name="type">The type of UI presenter to open.</param>
		/// <param name="initialData">The initial data to set.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>The presenter after the open request. Await <see cref="UiPresenter.OpenTransitionTask"/> for the transition.</returns>
		UniTask<UiPresenter> OpenUiAsync<TData>(Type type, TData initialData, CancellationToken cancellationToken = default) where TData : struct;

		/// <summary>
		/// Opens presenters at the instance addresses in the set, loading them as needed.
		/// </summary>
		/// <param name="setId">The ID of the UI set to open.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>Presenters in set order after their opens start. Await their transition tasks for completion.</returns>
		/// <exception cref="KeyNotFoundException">Thrown if the service does not contain a UI set with the specified ID.</exception>
		UniTask<UiPresenter[]> OpenUiSetAsync(int setId, CancellationToken cancellationToken = default);

		/// <summary>
		/// Starts closing a presenter. Await <see cref="UiPresenter.CloseTransitionTask"/> for the transition.
		/// </summary>
		/// <typeparam name="T">The type of UI presenter to close.</typeparam>
		/// <param name="destroy">Whether to unload the instance after closing.</param>
		void CloseUi<T>(bool destroy = false) where T : UiPresenter;

		/// <summary>
		/// Starts closing a presenter. Await <see cref="UiPresenter.CloseTransitionTask"/> for the transition.
		/// </summary>
		/// <param name="uiPresenter">The UI presenter to close.</param>
		/// <param name="destroy">Whether to unload the instance after closing.</param>
		void CloseUi<T>(T uiPresenter, bool destroy = false) where T : UiPresenter;

		/// <summary>
		/// Starts closing a presenter. Await <see cref="UiPresenter.CloseTransitionTask"/> for the transition.
		/// </summary>
		/// <param name="type">The type of UI presenter to close.</param>
		/// <param name="destroy">Whether to unload the instance after closing.</param>
		void CloseUi(Type type, bool destroy = false);

		/// <summary>
		/// Starts closing the specified instance. Await <see cref="UiPresenter.CloseTransitionTask"/> for the transition.
		/// </summary>
		/// <param name="type">The type of UI presenter to close.</param>
		/// <param name="instanceAddress">The instance address (empty string for default/singleton instances).</param>
		/// <param name="destroy">Whether to unload the instance after closing.</param>
		void CloseUi(Type type, string instanceAddress, bool destroy = false);

		/// <summary>
		/// Closes all visible UI presenters.
		/// </summary>
		void CloseAllUi();

		/// <summary>
		/// Closes all visible UI presenters in the given layer.
		/// </summary>
		/// <param name="layer">The layer to close UI presenters in.</param>
		void CloseAllUi(int layer);

		/// <summary>
		/// Closes all UI presenters that are part of the given UI set configuration.
		/// </summary>
		/// <param name="setId">The ID of the UI set configuration to close.</param>
		void CloseAllUiSet(int setId);
	}

	/// <inheritdoc cref="IUiService" />
	/// <remarks>
	/// This interface provides a way to initialize the UI service with the game's UI configurations.
	/// </remarks>
	public interface IUiServiceInit : IUiService, IDisposable
	{
		/// <summary>
		/// Registers presenter and set configurations and creates a UI root that persists across scenes.
		/// </summary>
		/// <remarks>Each presenter configuration requires a type and a non-empty loader address.</remarks>
		/// <exception cref="ArgumentNullException">The configuration asset is null.</exception>
		/// <exception cref="ArgumentException">
		/// A presenter type has no loader address, an address has no presenter type, or a set uses follow-target placement.
		/// </exception>
		void Init(UiConfigs configs);
	}
}