using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

// ReSharper disable CheckNamespace

namespace GameLovers.UiService
{
	/// <summary>Marks a presenter that accepts initial data when opened through the service.</summary>
	public interface IUiPresenterData
	{
	}

	/// <summary>Owns a UI instance's lifecycle, feature transitions, and GameObject visibility.</summary>
	public abstract class UiPresenter : MonoBehaviour
	{
		protected IUiService _uiService;
		private List<PresenterFeatureBase> _features;
		private UniTaskCompletionSource _openTransitionCompletion;
		private UniTaskCompletionSource _closeTransitionCompletion;
		private uint _openRevision;

		/// <summary>
		/// The instance address that uniquely identifies this presenter instance.
		/// Empty string for default/singleton instances.
		/// </summary>
		internal string InstanceAddress { get; private set; } = string.Empty;

		/// <summary>
		/// Gets the GameObject's local active state, which stays true during a pending close transition.
		/// </summary>
		public bool IsOpen => gameObject.activeSelf;

		/// <summary>
		/// Gets the task for the current open transition, or a completed task before the first open.
		/// </summary>
		public UniTask OpenTransitionTask => _openTransitionCompletion?.Task ?? UniTask.CompletedTask;

		/// <summary>
		/// Gets the task for the current close sequence, including when a reopen interrupts it.
		/// Unloading, when requested, follows completion.
		/// </summary>
		public UniTask CloseTransitionTask => _closeTransitionCompletion?.Task ?? UniTask.CompletedTask;

		/// <summary>
		/// One-time wiring done by <see cref="IUiService"/> on load: stores the owning service and this
		/// instance's address, discovers the presenter's features, then raises <c>OnInitialized</c>.
		/// </summary>
		internal void Init(IUiService uiService, string instanceAddress)
		{
			_uiService = uiService;
			InstanceAddress = instanceAddress ?? string.Empty;
			InitializeFeatures();
			OnInitialized();
		}

		/// <summary>
		/// Starts the open sequence fire-and-forget; awaiting it is what <c>OpenTransitionTask</c> is for.
		/// </summary>
		internal void InternalOpen()
		{
			_openRevision++;
			InternalOpenProcessAsync().Forget();
		}

		/// <summary>
		/// Starts the close sequence fire-and-forget, unloading this instance afterwards when
		/// <paramref name="destroy"/> is set. Awaiting it is what <c>CloseTransitionTask</c> is for.
		/// </summary>
		internal void InternalClose(bool destroy)
		{
			InternalCloseProcessAsync(destroy).Forget();
		}

		/// <summary>
		/// Starts closing this instance through its owning service.
		/// </summary>
		protected void Close(bool destroy)
		{
			_uiService.CloseUi(GetType(), InstanceAddress, destroy);
		}

		/// <summary>
		/// Called after the presenter has initialized its features.
		/// </summary>
		protected virtual void OnInitialized() {}

		/// <summary>
		/// Called after activation, before feature open callbacks and transition waits.
		/// </summary>
		protected virtual void OnOpened() {}

		/// <summary>
		/// Called at the start of closing, before feature close callbacks and transition waits.
		/// </summary>
		protected virtual void OnClosed() {}

		/// <summary>
		/// Called after open transitions finish, including when there are no transition features.
		/// </summary>
		protected virtual void OnOpenTransitionCompleted() {}

		/// <summary>
		/// Called after the presenter deactivates its GameObject at the end of closing.
		/// </summary>
		protected virtual void OnCloseTransitionCompleted() {}

		private async UniTask InternalOpenProcessAsync()
		{
			var completion = new UniTaskCompletionSource();
			_openTransitionCompletion = completion;

			NotifyFeaturesOpening();
			gameObject.SetActive(true);
			OnOpened();
			NotifyFeaturesOpened();

			await WaitForOpenTransitionsAsync();

			if (this && _openTransitionCompletion == completion)
			{
				OnOpenTransitionCompleted();
			}

			completion.TrySetResult();
		}

		private async UniTask InternalCloseProcessAsync(bool destroy)
		{
			var openRevision = _openRevision;
			var completion = new UniTaskCompletionSource();
			_closeTransitionCompletion = completion;

			NotifyFeaturesClosing();
			OnClosed();
			NotifyFeaturesClosed();

			// Feature callbacks can destroy the presenter before the transition starts.
			if (!this)
			{
				completion.TrySetResult();
				return;
			}

			await WaitForCloseTransitionsAsync();

			if (!this)
			{
				completion.TrySetResult();
				return;
			}

			// A reopen owns visibility from this point, even when the previous close requested destruction.
			if (openRevision != _openRevision)
			{
				completion.TrySetResult();
				return;
			}

			// The presenter owns deactivation after its features finish their transitions.
			gameObject.SetActive(false);

			OnCloseTransitionCompleted();

			completion.TrySetResult();

			if (destroy && this && openRevision == _openRevision)
			{
				// The service releases the instance through its loader.
				_uiService.UnloadUi(GetType(), InstanceAddress);
			}
		}

		private UniTask WaitForOpenTransitionsAsync()
		{
			if (_features == null || _features.Count == 0)
			{
				return UniTask.CompletedTask;
			}

			List<UniTask> tasks = null;
			foreach (var feature in _features)
			{
				if (feature is ITransitionFeature transitionFeature)
				{
					var task = transitionFeature.OpenTransitionTask;
					if (task.Status != UniTaskStatus.Succeeded)
					{
						tasks ??= new List<UniTask>();
						tasks.Add(task);
					}
				}
			}

			return tasks != null && tasks.Count > 0 ? UniTask.WhenAll(tasks) : UniTask.CompletedTask;
		}

		private UniTask WaitForCloseTransitionsAsync()
		{
			if (_features == null || _features.Count == 0)
			{
				return UniTask.CompletedTask;
			}

			List<UniTask> tasks = null;
			foreach (var feature in _features)
			{
				if (feature is ITransitionFeature transitionFeature)
				{
					var task = transitionFeature.CloseTransitionTask;
					if (task.Status != UniTaskStatus.Succeeded)
					{
						tasks ??= new List<UniTask>();
						tasks.Add(task);
					}
				}

			}

			return tasks != null && tasks.Count > 0 ? UniTask.WhenAll(tasks) : UniTask.CompletedTask;
		}

		private void InitializeFeatures()
		{
			_features = new List<PresenterFeatureBase>();
			GetComponents(_features);

			foreach (var feature in _features)
			{
				feature.OnPresenterInitialized(this);
			}
		}

		private void NotifyFeaturesOpening()
		{
			if (_features == null) return;
			
			foreach (var feature in _features)
			{
				feature.OnPresenterOpening();
			}
		}

		private void NotifyFeaturesOpened()
		{
			if (_features == null) return;
			
			foreach (var feature in _features)
			{
				feature.OnPresenterOpened();
			}
		}

		private void NotifyFeaturesClosing()
		{
			if (_features == null) return;
			
			foreach (var feature in _features)
			{
				feature.OnPresenterClosing();
			}
		}

		private void NotifyFeaturesClosed()
		{
			if (_features == null) return;
			
			foreach (var feature in _features)
			{
				feature.OnPresenterClosed();
			}
		}
	}

	/// <inheritdoc cref="UiPresenter"/>
	/// <remarks>
	/// Extends the <see cref="UiPresenter"/> behaviour to hold data of type <typeparamref name="T"/>
	/// </remarks>
	public abstract class UiPresenter<T> : UiPresenter, IUiPresenterData where T : struct
	{
		private T _data;

		/// <summary>
		/// Gets or sets the presenter's data. Every assignment invokes <see cref="OnSetData"/>.
		/// </summary>
		public T Data
		{
			get => _data;
			set
			{
				_data = value;
				OnSetData();
			}
		}

		/// <summary>
		/// Called after initial data is assigned and on later updates to <see cref="Data"/>.
		/// </summary>
		protected virtual void OnSetData() {}
	}
}

