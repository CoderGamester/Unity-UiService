using System;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace GameLovers.UiService
{
	/// <summary>Adds timed transitions after presenter activation and before deactivation.</summary>
	public class TimeDelayFeature : PresenterFeatureBase, ITransitionFeature
	{
		[SerializeField, Range(0f, float.MaxValue)] private float _openDelayInSeconds = 0.5f;
		[SerializeField, Range(0f, float.MaxValue)] private float _closeDelayInSeconds = 0.3f;

		private UniTaskCompletionSource _openTransitionCompletion;
		private UniTaskCompletionSource _closeTransitionCompletion;

		/// <summary>
		/// Gets the transition duration in seconds after activation.
		/// </summary>
		public float OpenDelayInSeconds => _openDelayInSeconds;

		/// <summary>
		/// Gets the transition duration in seconds before deactivation.
		/// </summary>
		public float CloseDelayInSeconds => _closeDelayInSeconds;

		/// <inheritdoc />
		public UniTask OpenTransitionTask => _openTransitionCompletion?.Task ?? UniTask.CompletedTask;

		/// <inheritdoc />
		public UniTask CloseTransitionTask => _closeTransitionCompletion?.Task ?? UniTask.CompletedTask;

		/// <inheritdoc />
		public override void OnPresenterOpened()
		{
			if (_openDelayInSeconds > 0)
			{
				OpenWithDelayAsync().Forget();
			}
		}

		/// <inheritdoc />
		public override void OnPresenterClosing()
		{
			if (_closeDelayInSeconds > 0 && Presenter && Presenter.gameObject)
			{
				CloseWithDelayAsync().Forget();
			}
		}

		internal void SetDelays(float openSeconds, float closeSeconds)
		{
			_openDelayInSeconds = openSeconds;
			_closeDelayInSeconds = closeSeconds;
		}

		/// <summary>
		/// Called when the presenter's opening delay starts.
		/// Override this in derived classes to add custom behavior.
		/// </summary>
		protected virtual void OnOpenStarted() { }

		/// <summary>
		/// Called when the presenter's opening delay is completed.
		/// Override this in derived classes to add custom behavior.
		/// </summary>
		protected virtual void OnOpenedCompleted() { }

		/// <summary>
		/// Called when the presenter's closing delay starts.
		/// Override this in derived classes to add custom behavior.
		/// </summary>
		protected virtual void OnCloseStarted() { }

		/// <summary>
		/// Called when the presenter's closing delay is completed.
		/// Override this in derived classes to add custom behavior.
		/// </summary>
		protected virtual void OnClosedCompleted() { }

		private async UniTask OpenWithDelayAsync()
		{
			var completion = new UniTaskCompletionSource();
			_openTransitionCompletion = completion;
			
			OnOpenStarted();

			await UniTask.Delay(TimeSpan.FromSeconds(_openDelayInSeconds));

			if (this && gameObject && _openTransitionCompletion == completion)
			{
				OnOpenedCompleted();
			}
			
			completion.TrySetResult();
		}

		private async UniTask CloseWithDelayAsync()
		{
			var completion = new UniTaskCompletionSource();
			_closeTransitionCompletion = completion;
			
			OnCloseStarted();

			await UniTask.Delay(TimeSpan.FromSeconds(_closeDelayInSeconds));

			if (this && gameObject && _closeTransitionCompletion == completion)
			{
				OnClosedCompleted();
			}
			
			completion.TrySetResult();
		}
	}
}
