using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;
using GameLovers.UiService;
using TMPro;

namespace GameLovers.UiService.Examples
{
	/// <summary>
	/// Example demonstrating multi-instance UI support.
	/// Shows how to create multiple instances of the same UI type (e.g., multiple popups, notifications).
	/// Uses UI buttons for input to avoid dependency on any specific input system.
	/// 
	/// Key concepts:
	/// - UiInstanceId: Combines Type + InstanceAddress for unique identification
	/// - Instance address: A string that distinguishes instances of the same type
	/// - Default instance: When instanceAddress is null/empty, it's the "singleton" instance
	/// </summary>
	public class MultiInstanceExample : MonoBehaviour
	{
		[SerializeField] private PrefabRegistryUiConfigs _uiConfigs;

		[Header("UI Buttons")]
		[SerializeField] private Button _spawnPopupButton;
		[SerializeField] private Button _closeAllButton;
		[SerializeField] private Button _closeRecentButton;
		[SerializeField] private Button _listActiveButton;

		[Header("UI Elements")]
		[SerializeField] private TMP_Text _statusText;
		
		private UiService _uiService;
		private int _popupCounter = 0;

		private void Start()
		{
			var loader = new PrefabRegistryUiAssetLoader(_uiConfigs);

			_uiService = new UiService(loader);
			_uiService.Init(_uiConfigs);
			
			_spawnPopupButton?.onClick.AddListener(SpawnNewPopupWrapper);
			_closeAllButton?.onClick.AddListener(CloseAllPopups);
			_closeRecentButton?.onClick.AddListener(CloseRecentPopup);
			_listActiveButton?.onClick.AddListener(ListActivePopups);
			
			UpdateStatus("Ready");
		}

		private void OnDestroy()
		{
			_spawnPopupButton?.onClick.RemoveListener(SpawnNewPopupWrapper);
			_closeAllButton?.onClick.RemoveListener(CloseAllPopups);
			_closeRecentButton?.onClick.RemoveListener(CloseRecentPopup);
			_listActiveButton?.onClick.RemoveListener(ListActivePopups);
			
			_uiService?.Dispose();
		}

		/// <summary>
		/// Spawn a new popup with a unique instance address
		/// </summary>
		public async UniTaskVoid SpawnNewPopup()
		{
			if (_uiService == null) return;

			_popupCounter++;
			var instanceAddress = $"popup_{_popupCounter}";
			var data = new NotificationData
			{
				Title = $"Notification #{_popupCounter}",
				Message = $"This is popup instance '{instanceAddress}'.\nClick to close or use Close Recent button.",
				InstanceAddress = instanceAddress
			};
			
			// A unique address lets this popup coexist with other instances of the same type.
			var presenter = await _uiService.LoadUiAsync(typeof(NotificationPopupPresenter), instanceAddress, openAfter: false);
			
			var popup = (NotificationPopupPresenter)presenter;
			popup.OnCloseRequested.AddListener(() => OnPopupClosed(instanceAddress));
			
			await _uiService.OpenUiAsync(typeof(NotificationPopupPresenter), instanceAddress, data);
			
			UpdateStatus($"Popup '{instanceAddress}' opened. Total active: {ActivePopupAddresses().Count()}");
		}

		/// <summary>
		/// Close the most recently opened popup
		/// </summary>
		public void CloseRecentPopup()
		{
			var instanceAddress = ActivePopupAddresses().LastOrDefault();
			if (instanceAddress == null)
			{
				UpdateStatus("No active popups to close.");
				return;
			}
			
			_uiService.CloseUi(typeof(NotificationPopupPresenter), instanceAddress, destroy: true);
			
			UpdateStatus($"Popup closed. Remaining: {ActivePopupAddresses().Count()}");
		}

		/// <summary>
		/// Close all active popups
		/// </summary>
		public void CloseAllPopups()
		{
			var activePopups = ActivePopupAddresses().ToList();
			if (activePopups.Count == 0)
			{
				UpdateStatus("No active popups to close.");
				return;
			}

			foreach (var instanceAddress in activePopups)
			{
				_uiService.CloseUi(typeof(NotificationPopupPresenter), instanceAddress, destroy: true);
			}

			UpdateStatus($"Closed all {activePopups.Count} popups...");
		}

		/// <summary>
		/// List all active popup instances
		/// </summary>
		public void ListActivePopups()
		{
			var sb = new StringBuilder("=== Active Popup Instances ===");

			UpdateStatus("Check console for active popup instances list.");

			var activePopups = ActivePopupAddresses().ToList();
			foreach (var instanceAddress in activePopups)
			{
				var instanceId = new UiInstanceId(typeof(NotificationPopupPresenter), instanceAddress);
				var isVisible = _uiService.IsVisible<NotificationPopupPresenter>(instanceAddress);

				sb.Append($"\n  - {instanceId} (visible: {isVisible})");
			}

			sb.Append($"\nTotal: {activePopups.Count} popups");
			Debug.Log(sb.ToString());
		}

		/// <summary>
		/// Called by popups when they want to close themselves
		/// </summary>
		public void OnPopupClosed(string instanceAddress)
		{
			var remaining = ActivePopupAddresses().Count(address => address != instanceAddress);
			UpdateStatus($"Popup '{instanceAddress}' self-closed. Remaining: {remaining}");
		}
		
		private IEnumerable<string> ActivePopupAddresses()
		{
			return _uiService.VisiblePresenters
				.Where(instance => instance.PresenterType == typeof(NotificationPopupPresenter))
				.Select(instance => instance.InstanceAddress);
		}

		private void SpawnNewPopupWrapper()
		{
			SpawnNewPopup().Forget();
		}

		private void UpdateStatus(string message)
		{
			if (_statusText != null)
			{
				_statusText.text = message;
			}
		}
	}
}
