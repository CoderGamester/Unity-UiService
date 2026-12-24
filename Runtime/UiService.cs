using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

// ReSharper disable CheckNamespace

namespace GameLovers.UiService
{
	/// <inheritdoc />
	public class UiService : IUiServiceInit
	{
		public static readonly UnityEvent<DeviceOrientation, DeviceOrientation> OnOrientationChanged = new ();
		public static readonly UnityEvent<Vector2, Vector2> OnResolutionChanged = new ();

		/// <summary>
		/// Internal static reference to the most recently created UiService instance.
		/// Used by editor tools to access the active service during play mode.
		/// Only accessible to editor code within this package.
		/// </summary>
		internal static UiService CurrentService { get; private set; }
		
		private readonly IUiAssetLoader _assetLoader;
		private readonly CancellationTokenSource _loadLifetime = new ();
		private readonly IDictionary<Type, UiConfig> _uiConfigs = new Dictionary<Type, UiConfig>();
		private readonly IList<UiInstanceId> _visibleUiList = new List<UiInstanceId>();
		private readonly IDictionary<int, UiSetConfig> _uiSets = new Dictionary<int, UiSetConfig>();
		private readonly IDictionary<Type, IList<UiInstance>> _uiPresenters = new Dictionary<Type, IList<UiInstance>>();

		private readonly IReadOnlyDictionary<int, UiSetConfig> _uiSetsReadOnly;
		private readonly IReadOnlyList<UiInstanceId> _visiblePresentersReadOnly;
		private readonly IUiInputRouter _inputRouter;

		private Transform _uiParent;
		private IUiPlacement _placement;
		private bool _disposed;

		/// <inheritdoc />
		public IReadOnlyDictionary<int, UiSetConfig> UiSets => _uiSetsReadOnly;

		/// <inheritdoc />
		public IReadOnlyList<UiInstanceId> VisiblePresenters => _visiblePresentersReadOnly;

		public UiService() : this(new AddressablesUiAssetLoader()) { }

		public UiService(IUiAssetLoader assetLoader)
			: this(assetLoader, null, null)
		{
		}

		public UiService(IUiAssetLoader assetLoader, IUiPlacement placement)
			: this(assetLoader, placement, null)
		{
		}

		public UiService(
			IUiAssetLoader assetLoader,
			IUiPlacement placement,
			IUiInputRouter inputRouter)
		{
			_assetLoader = assetLoader;
			_placement = placement;
			_inputRouter = inputRouter;
			
			// Set static reference for editor/debugging access
			CurrentService = this;
			
			// Initialize readonly wrappers to avoid allocations on property access
			_uiSetsReadOnly = new ReadOnlyDictionary<int, UiSetConfig>(_uiSets);
			_visiblePresentersReadOnly = new ReadOnlyCollection<UiInstanceId>(_visibleUiList);
		}

		/// <inheritdoc />
		public void Init(UiConfigs configs)
		{
			if (configs == null)
			{
				throw new ArgumentNullException(nameof(configs), "UiConfigs cannot be null");
			}

			var uiConfigs = configs.Configs;
			var sets = configs.Sets;

			foreach (var uiConfig in uiConfigs)
			{
				if (string.IsNullOrEmpty(uiConfig.Address))
				{
					throw new ArgumentException($"UiConfig for type '{uiConfig.UiType.Name}' has empty address. This UI will fail to load.");
				}
				if (uiConfig.UiType == null)
				{
					throw new ArgumentException($"UiConfig with address '{uiConfig.Address}' has null UiType, skipping");
				}

				if (uiConfig.Layer < 0)
				{
					Debug.LogWarning($"UiConfig for type '{uiConfig.UiType.Name}' has negative layer number ({uiConfig.Layer}). This may cause unexpected behavior.");
				}
				if (uiConfig.Layer > 1000)
				{
					Debug.LogWarning($"UiConfig for type '{uiConfig.UiType.Name}' has very high layer number ({uiConfig.Layer}). Consider using lower values for better organization.");
				}

				AddUiConfig(uiConfig);
			}

			foreach (var set in sets)
			{
				AddUiSet(set);
			}

			ValidateSetPlacements();

			_uiParent = new GameObject("Ui").transform;
			_placement ??= new DefaultUiPlacement(_uiParent);

			_uiParent.gameObject.AddComponent<UiServiceMonoComponent>();
			Object.DontDestroyOnLoad(_uiParent.gameObject);
		}

		/// <inheritdoc />
		public List<UiInstance> GetLoadedPresenters()
		{
			var list = new List<UiInstance>();
			
			foreach (var kvp in _uiPresenters)
			{
				list.AddRange(kvp.Value);
			}
			
			return list;
		}

		/// <inheritdoc />
		public T GetUi<T>() where T : UiPresenter
		{
			return GetUi<T>(ResolveInstanceAddress(typeof(T)));
		}
		
		/// <summary>
		/// Requests the UI of given type <typeparamref name="T"/> with the specified instance address
		/// </summary>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <exception cref="KeyNotFoundException">
		/// Thrown if the service does NOT contain an <see cref="UiPresenter"/> of the given type and instance address
		/// </exception>
		public T GetUi<T>(string instanceAddress) where T : UiPresenter
		{
			if (!TryFindPresenter(typeof(T), instanceAddress, out var presenter))
			{
				throw new KeyNotFoundException($"UI presenter of type {typeof(T).Name} with instance '{instanceAddress ?? "default"}' not found.");
			}
			return presenter as T;
		}

		/// <inheritdoc />
		public bool IsVisible<T>() where T : UiPresenter
		{
			return IsVisible<T>(ResolveInstanceAddress(typeof(T)));
		}
		
		/// <summary>
		/// Requests the visible state of the given UI type <typeparamref name="T"/> with the specified instance address
		/// </summary>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		public bool IsVisible<T>(string instanceAddress) where T : UiPresenter
		{
			var instanceId = new UiInstanceId(typeof(T), instanceAddress);
			return _visibleUiList.Contains(instanceId);
		}

		/// <inheritdoc />
		public void AddUiConfig(UiConfig config)
		{
			if (!_uiConfigs.TryAdd(config.UiType, config))
			{
				Debug.LogWarning($"The UiConfig {config.Address} was already added");
			}
		}

		/// <inheritdoc />
		public void AddUiSet(UiSetConfig uiSet)
		{
			if (!_uiSets.TryAdd(uiSet.SetId, uiSet))
			{
				Debug.LogWarning($"The Ui Configuration with the id {uiSet.SetId.ToString()} was already added");
			}
		}

		/// <inheritdoc />
		public void AddUi<T>(T ui, int layer, bool openAfter = false) where T : UiPresenter
		{
			AddUi(ui, layer, string.Empty, openAfter);
		}
		
		/// <summary>
		/// Adds a UI presenter to the service with an optional instance address
		/// </summary>
		/// <param name="ui">The UI presenter to add</param>
		/// <param name="layer">The layer to include the UI presenter in</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <param name="openAfter">Whether to open the UI presenter after adding it</param>
		public void AddUi<T>(T ui, int layer, string instanceAddress, bool openAfter = false) where T : UiPresenter
		{
			var type = ui.GetType().UnderlyingSystemType;
			var instanceId = new UiInstanceId(type, instanceAddress);

			// Check if already exists
			if (TryFindPresenter(type, instanceAddress, out _))
			{
				Debug.LogWarning($"The Ui {instanceId} was already added");
				return;
			}
			
			// Add to type-indexed collection
			if (!_uiPresenters.TryGetValue(type, out var instanceList))
			{
				instanceList = new List<UiInstance>();
				_uiPresenters[type] = instanceList;
			}
			instanceList.Add(new UiInstance(type, instanceAddress, ui));
			
			ApplySurfaceOrder(ui, layer);

			ui.Init(this, instanceAddress);

			if (openAfter)
			{
				OpenUi(instanceId);
			}
		}

		/// <inheritdoc />
		public bool RemoveUi<T>() where T : UiPresenter
		{
			return RemoveUi(typeof(T));
		}

		/// <inheritdoc />
		public bool RemoveUi<T>(T uiPresenter) where T : UiPresenter
		{
			return RemoveUi(uiPresenter.GetType().UnderlyingSystemType, uiPresenter.InstanceAddress);
		}

		/// <inheritdoc />
		public bool RemoveUi(Type type)
		{
			return RemoveUi(type, ResolveInstanceAddress(type));
		}
		
		/// <summary>
		/// Removes the UI of the specified type and instance address from the service without unloading it
		/// </summary>
		/// <param name="type">The type of UI to remove</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <returns>True if the UI was removed, false otherwise</returns>
		public bool RemoveUi(Type type, string instanceAddress)
		{
			var instanceId = new UiInstanceId(type, instanceAddress);
			_visibleUiList.Remove(instanceId);
			
			if (!_uiPresenters.TryGetValue(type, out var instanceList))
			{
				return false;
			}

			// Find and remove the instance
			for (int i = 0; i < instanceList.Count; i++)
			{
				if (instanceList[i].Address == instanceAddress)
				{
					instanceList.RemoveAt(i);
					
					// Clean up empty type entry
					if (instanceList.Count == 0)
					{
						_uiPresenters.Remove(type);
					}
					
					return true;
				}
			}
			
			return false;
		}

		/// <inheritdoc />
		public List<UiPresenter> RemoveUiSet(int setId)
		{
			if (!_uiSets.TryGetValue(setId, out var set))
			{
				throw new KeyNotFoundException($"UI Set with id {setId} not found.");
			}
			
			var list = new List<UiPresenter>();

			foreach (var instanceId in set.UiInstanceIds)
			{
				if (!TryFindPresenter(instanceId.PresenterType, instanceId.InstanceAddress, out var ui))
				{
					continue;
				}

				RemoveUi(instanceId.PresenterType, instanceId.InstanceAddress);

				list.Add(ui);
			}

			return list;
		}

		/// <inheritdoc />
		public async UniTask<T> LoadUiAsync<T>(bool openAfter = false, CancellationToken cancellationToken = default) where T : UiPresenter
		{
			return await LoadUiAsync(typeof(T), openAfter, cancellationToken) as T;
		}

		/// <summary>
		/// Loads a presenter under a runtime target when its configuration uses follow-target placement.
		/// </summary>
		/// <remarks>
		/// Deliberately absent from <see cref="IUiService"/>. A follow target is a caller-supplied
		/// runtime reference that no set-driven or type-driven load can supply, so it stays on the
		/// concrete service alongside the other instance-address overloads.
		/// </remarks>
		public async UniTask<T> LoadUiAsync<T>(
			Transform followTarget,
			bool openAfter = false,
			CancellationToken cancellationToken = default) where T : UiPresenter
		{
			var config = GetLoadConfig(typeof(T));
			return await LoadUiAsync(typeof(T), config.Address, followTarget, openAfter, cancellationToken) as T;
		}

		/// <inheritdoc />
		public async UniTask<UiPresenter> LoadUiAsync(Type type, bool openAfter = false, CancellationToken cancellationToken = default)
		{
			// The default address must agree with the address used by UI sets.
			var config = GetLoadConfig(type);
			return await LoadUiAsync(type, config.Address, openAfter, cancellationToken);
		}
		
		/// <summary>
		/// Loads the UI of the specified type asynchronously with an optional instance address
		/// </summary>
		/// <param name="type">The type of UI to load</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <param name="openAfter">Whether to open the UI after loading</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation</param>
		/// <returns>A task that completes with the loaded UI</returns>
		public async UniTask<UiPresenter> LoadUiAsync(Type type, string instanceAddress, bool openAfter = false, CancellationToken cancellationToken = default)
		{
			return await LoadUiAsync(type, instanceAddress, null, openAfter, cancellationToken);
		}

		/// <summary>
		/// Loads a UI presenter using a runtime target when its config uses follow-target placement.
		/// </summary>
		/// <param name="type">The type of UI presenter to load.</param>
		/// <param name="instanceAddress">The address that identifies this presenter instance.</param>
		/// <param name="followTarget">The runtime parent required by follow-target placement.</param>
		/// <param name="openAfter">Whether to open the presenter after loading it.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation.</param>
		/// <returns>A task that completes with the loaded presenter.</returns>
		public async UniTask<UiPresenter> LoadUiAsync(
			Type type,
			string instanceAddress,
			Transform followTarget,
			bool openAfter = false,
			CancellationToken cancellationToken = default)
		{
			var config = GetLoadConfig(type);
			cancellationToken.ThrowIfCancellationRequested();
			var instanceId = new UiInstanceId(type, instanceAddress);
			
			if (TryFindPresenter(type, instanceAddress, out var existingUi))
			{
				Debug.LogWarning($"The Ui {instanceId} was already loaded");

				return existingUi;
			}

			var lifetimeToken = _loadLifetime.Token;
			using var linkedCancellation = cancellationToken.CanBeCanceled
				? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetimeToken)
				: null;
			var loadToken = linkedCancellation?.Token ?? lifetimeToken;
			var parent = ResolvePlacement(config.Placement, followTarget);
			loadToken.ThrowIfCancellationRequested();
			var gameObject = await _assetLoader.InstantiatePrefab(config, parent, loadToken);

			if (loadToken.IsCancellationRequested)
			{
				_assetLoader.UnloadAsset(gameObject);
				loadToken.ThrowIfCancellationRequested();
			}

			// Double check if the same UiPresenter was already loaded. This can happen if the coder spam calls LoadUiAsync
			if (TryFindPresenter(type, instanceAddress, out var uiDouble))
			{
				_assetLoader.UnloadAsset(gameObject);

				return uiDouble;
			}

			var uiPresenter = gameObject.GetComponent<UiPresenter>();

			gameObject.SetActive(false);
			AddUi(uiPresenter, config.Layer, instanceAddress, openAfter);
			ValidateSurfaceSpace(uiPresenter, config.Space);

			return uiPresenter;
		}

		/// <inheritdoc />
		public IList<UniTask<UiPresenter>> LoadUiSetAsync(int setId)
		{
			var uiTasks = new List<UniTask<UiPresenter>>();

			if (_uiSets.TryGetValue(setId, out var set))
			{
				foreach (var instanceId in set.UiInstanceIds)
				{
					if (TryFindPresenter(instanceId.PresenterType, instanceId.InstanceAddress, out _))
					{
						continue;
					}

					uiTasks.Add(LoadUiAsync(instanceId.PresenterType, instanceId.InstanceAddress));
				}
			}

			return uiTasks;
		}

		/// <inheritdoc />
		public void UnloadUi<T>() where T : UiPresenter
		{
			UnloadUi(typeof(T));
		}

		/// <inheritdoc />
		public void UnloadUi<T>(T uiPresenter) where T : UiPresenter
		{
			UnloadUi(uiPresenter.GetType().UnderlyingSystemType, uiPresenter.InstanceAddress);
		}

		/// <inheritdoc />
		public void UnloadUi(Type type)
		{
			UnloadUi(type, ResolveInstanceAddress(type));
		}
		
		/// <summary>
		/// Unloads the UI of the specified type and instance address
		/// </summary>
		/// <param name="type">The type of UI to unload</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		public void UnloadUi(Type type, string instanceAddress)
		{
			var instanceId = new UiInstanceId(type, instanceAddress);
			
			if (!TryFindPresenter(type, instanceAddress, out var ui))
			{
				throw new KeyNotFoundException($"Cannot unload UI {instanceId}. It is not loaded.");
			}
			
			var config = _uiConfigs[type];
			
			RemoveUi(type, instanceAddress);

			// Unity can destroy the presenter before its owner is disposed.
			if (ui != null)
			{
				_assetLoader.UnloadAsset(ui.gameObject);
			}
		}

		/// <inheritdoc />
		public void UnloadUiSet(int setId)
		{
			var set = _uiSets[setId];

			foreach (var instanceId in set.UiInstanceIds)
			{
				if (TryFindPresenter(instanceId.PresenterType, instanceId.InstanceAddress, out _))
				{
					UnloadUi(instanceId.PresenterType, instanceId.InstanceAddress);
				}
			}
		}

		/// <inheritdoc />
		public async UniTask<T> OpenUiAsync<T>(CancellationToken cancellationToken = default) where T : UiPresenter
		{
			return await OpenUiAsync(typeof(T), cancellationToken) as T;
		}

		/// <inheritdoc />
		public async UniTask<UiPresenter> OpenUiAsync(Type type, CancellationToken cancellationToken = default)
		{
			// Use config.Address as the default/singleton instance address to ensure consistency with UI set operations. ResolveInstanceAddress is only for existing instances
			if (!_uiConfigs.TryGetValue(type, out var config))
			{
				throw new KeyNotFoundException($"The UiConfig of type {type} was not added to the service. Call {nameof(AddUiConfig)} first");
			}
			return await OpenUiAsync(type, config.Address, cancellationToken);
		}
		
		/// <summary>
		/// Opens a UI presenter asynchronously with an optional instance address
		/// </summary>
		/// <param name="type">The type of UI presenter to open</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation</param>
		public async UniTask<UiPresenter> OpenUiAsync(Type type, string instanceAddress, CancellationToken cancellationToken = default)
		{
			var ui = await GetOrLoadUiAsync(type, instanceAddress, cancellationToken);

			OpenUi(new UiInstanceId(type, instanceAddress));

			return ui;
		}

		/// <inheritdoc />
		public async UniTask<T> OpenUiAsync<T, TData>(TData initialData, CancellationToken cancellationToken = default) 
			where T : class, IUiPresenterData 
			where TData : struct
		{
			return await OpenUiAsync(typeof(T), initialData, cancellationToken) as T;
		}

		/// <inheritdoc />
		public async UniTask<UiPresenter> OpenUiAsync<TData>(Type type, TData initialData, CancellationToken cancellationToken = default) where TData : struct
		{
			// Use config.Address as the default/singleton instance address to ensure consistency with UI set operations. ResolveInstanceAddress is only for existing instances
			if (!_uiConfigs.TryGetValue(type, out var config))
			{
				throw new KeyNotFoundException($"The UiConfig of type {type} was not added to the service. Call {nameof(AddUiConfig)} first");
			}
			return await OpenUiAsync(type, config.Address, initialData, cancellationToken);
		}
		
		/// <summary>
		/// Opens a UI presenter asynchronously with initial data and an optional instance address
		/// </summary>
		/// <param name="type">The type of UI presenter to open</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <param name="initialData">The initial data to set</param>
		/// <param name="cancellationToken">Cancellation token to cancel the operation</param>
		public async UniTask<UiPresenter> OpenUiAsync<TData>(Type type, string instanceAddress, TData initialData, CancellationToken cancellationToken = default) where TData : struct
		{
			var ui = await GetOrLoadUiAsync(type, instanceAddress, cancellationToken);

			if (ui is UiPresenter<TData> uiPresenter)
			{
				uiPresenter.Data = initialData;
			}
			else
			{
				Debug.LogError($"The UiPresenter {type} is not a {nameof(UiPresenter<TData>)} type. " +
							$"Implement UiPresenter<{typeof(TData).Name}> to allow it to open with initial defined data");
				return ui;
			}
			
			OpenUi(new UiInstanceId(type, instanceAddress));

			return ui;
		}

		/// <inheritdoc />
		public void CloseUi<T>(bool destroy = false) where T : UiPresenter
		{
			CloseUi(typeof(T), destroy);
		}

		/// <inheritdoc />
		public void CloseUi<T>(T uiPresenter, bool destroy = false) where T : UiPresenter
		{
			CloseUi(uiPresenter.GetType().UnderlyingSystemType, uiPresenter.InstanceAddress, destroy);
		}

		/// <inheritdoc />
		public void CloseUi(Type type, bool destroy = false)
		{
			CloseUi(type, ResolveInstanceAddress(type), destroy);
		}
		
		/// <summary>
		/// Closes a UI presenter with an optional instance address and optionally destroys its assets
		/// </summary>
		/// <param name="type">The type of UI presenter to close</param>
		/// <param name="instanceAddress">Optional instance address. Use null for default/singleton instance.</param>
		/// <param name="destroy">Whether to destroy the UI presenter's assets</param>
		public void CloseUi(Type type, string instanceAddress, bool destroy = false)
		{
			var instanceId = new UiInstanceId(type, instanceAddress);
			
			if (!_visibleUiList.Contains(instanceId))
			{
				Debug.LogWarning($"Is trying to close the {instanceId} ui but is not open");
				return;
			}

			_visibleUiList.Remove(instanceId);
			
			if (TryFindPresenter(type, instanceAddress, out var presenter))
			{
				presenter.InternalClose(destroy);
			}
		}

		/// <inheritdoc />
		public void CloseAllUi()
		{
			foreach (var instanceId in _visibleUiList)
			{
				if (TryFindPresenter(instanceId.PresenterType, instanceId.InstanceAddress, out var presenter))
				{
					presenter.InternalClose(false);
				}
			}

			_visibleUiList.Clear();
		}

		/// <inheritdoc />
		public void CloseAllUi(int layer)
		{
			for (int i = _visibleUiList.Count - 1; i >= 0; i--)
			{
				var instanceId = _visibleUiList[i];

				if (_uiConfigs.TryGetValue(instanceId.PresenterType, out var config) && config.Layer == layer)
				{
					if (TryFindPresenter(instanceId.PresenterType, instanceId.InstanceAddress, out var presenter))
					{
						presenter.InternalClose(false);
					}
					_visibleUiList.Remove(instanceId);
				}
			}
		}

		/// <inheritdoc />
		public void CloseAllUiSet(int setId)
		{
			var set = _uiSets[setId];

			foreach (var instanceId in set.UiInstanceIds)
			{
				CloseUi(instanceId.PresenterType, instanceId.InstanceAddress);
			}
		}

		/// <inheritdoc />
		public async UniTask<UiPresenter[]> OpenUiSetAsync(int setId, CancellationToken cancellationToken = default)
		{
			if (!_uiSets.TryGetValue(setId, out var set))
			{
				throw new KeyNotFoundException($"UI Set with id {setId} not found.");
			}

			var openTasks = new List<UniTask<UiPresenter>>(set.UiInstanceIds.Length);
			
			foreach (var instanceId in set.UiInstanceIds)
			{
				openTasks.Add(OpenUiAsync(instanceId.PresenterType, instanceId.InstanceAddress, cancellationToken));
			}

			return await UniTask.WhenAll(openTasks);
		}

		/// <summary>
		/// Disposes of the UI service, cleaning up all resources and unsubscribing from events.
		/// </summary>
		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;

			// Clear static reference
			if (CurrentService == this)
			{
				CurrentService = null;
			}

			try
			{
				_loadLifetime.Cancel();
			}
			catch (AggregateException exception)
			{
				Debug.LogWarning($"UI load cancellation failed during disposal: {exception.Message}");
			}
			finally
			{
				_loadLifetime.Dispose();
			}

			// Close all visible UI
			CloseAllUi();

			// Unload all UI presenters
			var presenterInstances = new List<UiInstanceId>();
			foreach (var kvp in _uiPresenters)
			{
				var type = kvp.Key;
				foreach (var instance in kvp.Value)
				{
					presenterInstances.Add(new UiInstanceId(type, instance.Address));
				}
			}
			
			foreach (var instanceId in presenterInstances)
			{
				try
				{
					UnloadUi(instanceId.PresenterType, instanceId.InstanceAddress);
				}
				catch (Exception ex)
				{
					Debug.LogWarning($"Failed to unload UI {instanceId} during disposal: {ex.Message}");
				}
			}

			// Clear all collections
			_uiPresenters.Clear();
			_visibleUiList.Clear();
			_uiConfigs.Clear();
			_uiSets.Clear();

			// Clean up static events
			// Note: We don't call RemoveAllListeners on static UnityEvents as it would affect other instances

			// Destroy UI parent GameObject
			if (_uiParent != null)
			{
				Object.Destroy(_uiParent.gameObject);
				_uiParent = null;
			}
		}

		private bool TryFindPresenter(Type type, string address, out UiPresenter presenter)
		{
			if (_uiPresenters.TryGetValue(type, out var instances))
			{
				foreach (var instance in instances)
				{
					if (instance.Address == address)
					{
						presenter = instance.Presenter;
						return true;
					}
				}
			}

			presenter = null;
			return false;
		}

		private void ApplySurfaceOrder(UiPresenter presenter, int layer)
		{
			if (UiSurfaceResolver.TryResolve(presenter.gameObject, out var surface))
			{
				surface.ApplyOrder(layer);
				_inputRouter?.Prepare(presenter, surface);
				return;
			}

			Debug.LogWarning(
				$"[UiService] Presenter '{presenter.GetType().Name}' on GameObject '{presenter.gameObject.name}' has no UI surface. " +
				$"Add a Canvas, UIDocument, or component implementing {nameof(IUiSurface)} so layer {layer} can be applied.",
				presenter);
		}

		private Transform ResolvePlacement(UiPlacementSpace placement, Transform followTarget)
		{
			if (_placement != null)
			{
				return _placement.Resolve(placement, followTarget);
			}

			if (placement == UiPlacementSpace.ScreenRoot)
			{
				return _uiParent;
			}

			throw new InvalidOperationException(
				$"{nameof(UiService)} must be initialized before resolving {placement} placement.");
		}

		private void ValidateSetPlacements()
		{
			// A set load has no caller-supplied follow target, so a FollowTarget member could only
			// fail later inside DefaultUiPlacement. Reject the combination at Init where the config
			// author can still see which set and which presenter are wrong.
			foreach (var set in _uiSets.Values)
			{
				foreach (var instanceId in set.UiInstanceIds)
				{
					if (!_uiConfigs.TryGetValue(instanceId.PresenterType, out var config) ||
						config.Placement != UiPlacementSpace.FollowTarget)
					{
						continue;
					}

					throw new ArgumentException(
						$"UiConfig for type '{instanceId.PresenterType.Name}' uses {nameof(UiPlacementSpace.FollowTarget)} " +
						$"placement but belongs to UI set {set.SetId}. A set load cannot supply a follow target. " +
						$"Load it directly through {nameof(LoadUiAsync)} or change its placement.");
				}
			}
		}

		private void ValidateSurfaceSpace(UiPresenter presenter, UiSurfaceSpace expectedSpace)
		{
			if (!UiSurfaceResolver.TryResolve(presenter.gameObject, out var surface) ||
				surface.SurfaceSpace == expectedSpace)
			{
				return;
			}

			Debug.LogWarning(
				$"[UiService] Presenter '{presenter.GetType().Name}' resolved as {surface.SurfaceSpace}, " +
				$"but its UiConfig declares {expectedSpace}. Update the prefab or config so placement, ordering, and input agree.",
				presenter);
		}

		private void OpenUi(UiInstanceId instanceId)
		{
			if (_visibleUiList.Contains(instanceId))
			{
				Debug.LogWarning($"Is trying to open the {instanceId} ui but is already open");
				return;
			}

			if (TryFindPresenter(instanceId.PresenterType, instanceId.InstanceAddress, out var presenter))
			{
				presenter.InternalOpen();
				_visibleUiList.Add(instanceId);
			}
		}

		private UiConfig GetLoadConfig(Type type)
		{
			if (_disposed)
			{
				throw new ObjectDisposedException(nameof(UiService));
			}

			if (!_uiConfigs.TryGetValue(type, out var config))
			{
				throw new KeyNotFoundException($"The UiConfig of type {type} was not added to the service. Call {nameof(AddUiConfig)} first");
			}

			return config;
		}

		private async UniTask<UiPresenter> GetOrLoadUiAsync(Type type, string instanceAddress, CancellationToken cancellationToken = default)
		{
			if (!TryFindPresenter(type, instanceAddress, out var ui))
			{
				ui = await LoadUiAsync(type, instanceAddress, false, cancellationToken);
			}

			return ui;
		}

		// Resolves against ALREADY-LOADED instances only, so it must not be used by Load/Open paths that
		// create new ones. Multiple instances resolve to the first found, with a warning.
		private string ResolveInstanceAddress(Type type)
		{
			if (!_uiPresenters.TryGetValue(type, out var instances))
			{
				// No instances loaded - return empty string for default/singleton instance
				return string.Empty;
			}
			
			if (instances.Count == 1)
			{
				return instances[0].Address;
			}
			
			// Multiple instances found - log warning and return the first
			var instanceNames = new List<string>(instances.Count);
			foreach (var instance in instances)
			{
				instanceNames.Add(string.IsNullOrEmpty(instance.Address) ? "default" : instance.Address);
			}
			
			var firstMatch = instances[0];
			var selectedName = string.IsNullOrEmpty(firstMatch.Address) ? "default" : firstMatch.Address;
			Debug.LogWarning($"[UiService] Ambiguous call for {type.Name}: found {instances.Count} instances [{string.Join(", ", instanceNames)}]. " +
							$"Using '{selectedName}'. Specify instance address explicitly to avoid ambiguity.");
			
			return firstMatch.Address;
		}
	}
}