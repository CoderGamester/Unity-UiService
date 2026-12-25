using System;
using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GameLovers.UiService.Tests.PlayMode
{
	/// <summary>
	/// Tests for TimeDelayFeature functionality.
	/// </summary>
	[TestFixture]
	public class TimeDelayFeatureTests
	{
		private static readonly bool[] _destroyOnCloseCases = { false, true };
		private static readonly bool[] _openingCases = { true, false };

		private MockAssetLoader _mockLoader;
		private UiService _service;

		[SetUp]
		public void Setup()
		{
			_mockLoader = new MockAssetLoader();
			_mockLoader.RegisterPrefab<TestTimeDelayPresenter>("delay_presenter");
			
			_service = new UiService(_mockLoader);
			
			var configs = TestHelpers.CreateTestConfigs(
				TestHelpers.CreateTestConfig(typeof(TestTimeDelayPresenter), "delay_presenter", 0)
			);
			_service.Init(configs);
		}

		[TearDown]
		public void TearDown()
		{
			_service?.Dispose();
			_mockLoader?.Cleanup();
		}

		[UnityTest]
		// ADMIT: TimeDelayFeature.OpenDelayInSeconds must return the configured field; a getter reporting 0
		// hides a delay the presenter still waits on.
		// RCR: TimeDelayFeature.cs OpenDelayInSeconds - `=> _openDelayInSeconds` -> `=> 0f` -> RED
		// (expected 0.1, was 0). OnPresenterOpened reads the field directly, so the transition siblings stay
		// green - this getter is this test's own pin. 2026-08-04
		public IEnumerator TimeDelayFeature_ConfiguredDelays_AreExposedByTheGetters()
		{
			// Act
			var task = _service.LoadUiAsync(typeof(TestTimeDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestTimeDelayPresenter;

			// Assert - the values TestTimeDelayPresenter writes through SetDelays, not the serialized defaults
			Assert.IsNotNull(presenter.DelayFeature);
			Assert.AreEqual(0.1f, presenter.DelayFeature.OpenDelayInSeconds, 0.001f);
			Assert.AreEqual(0.05f, presenter.DelayFeature.CloseDelayInSeconds, 0.001f);
			Assert.AreNotEqual(0f, presenter.DelayFeature.OpenDelayInSeconds,
				"A zero open delay would skip OnPresenterOpened's OpenWithDelayAsync branch entirely.");
		}

		[UnityTest]
		// ADMIT: exercises UiPresenter.InternalOpenProcessAsync's transition-completed notification for a TimeDelayFeature presenter; no unique one-line pin.
		// RCR: no isolated mutation - reddens under OpenTransitionCompleted_AlwaysCalled's mutation (radius 11, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator TimeDelayFeature_OnOpen_NotifiesTransitionCompleted()
		{
			// Act
			var task = _service.OpenUiAsync(typeof(TestTimeDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestTimeDelayPresenter;

			// Wait for presenter's open transition to complete
			yield return presenter.OpenTransitionTask.ToCoroutine();

			// Assert
			Assert.IsTrue(presenter.WasOpenTransitionCompleted);
		}

		[UnityTest]
		// ADMIT: exercises UiPresenter.InternalCloseProcessAsync's transition-completed notification for a TimeDelayFeature presenter; no unique one-line pin.
		// RCR: no isolated mutation - reddens under CloseTransitionCompleted_AlwaysCalled's mutation (radius 6, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator TimeDelayFeature_OnClose_NotifiesTransitionCompleted()
		{
			// Arrange
			var task = _service.OpenUiAsync(typeof(TestTimeDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestTimeDelayPresenter;
			
			// Wait for open transition
			yield return presenter.OpenTransitionTask.ToCoroutine();

			// Act - Close
			_service.CloseUi(typeof(TestTimeDelayPresenter));
			
			// Wait for close transition
			yield return presenter.CloseTransitionTask.ToCoroutine();

			// Assert
			Assert.IsTrue(presenter.WasCloseTransitionCompleted);
		}

		[UnityTest]
		// ADMIT: exercises UiPresenter.InternalCloseProcessAsync's SetActive(false) after a TimeDelayFeature close delay; no unique one-line pin.
		// RCR: no isolated mutation - reddens under CloseUi_OpenUi_ClosesSuccessfully's mutation (radius 8, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator TimeDelayFeature_OnClose_DeactivatesGameObject()
		{
			// Arrange
			var task = _service.OpenUiAsync(typeof(TestTimeDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestTimeDelayPresenter;
			yield return presenter.OpenTransitionTask.ToCoroutine();

			// Act
			_service.CloseUi(typeof(TestTimeDelayPresenter));
			yield return presenter.CloseTransitionTask.ToCoroutine();

			// Assert - Presenter should have deactivated the GameObject after transition
			Assert.IsFalse(presenter.IsOpen);
		}

		[UnityTest, Timeout(10000)]
		// ADMIT: UiPresenter.InternalCloseProcessAsync must leave a reopened presenter active after a superseded close.
		// RCR: UiPresenter.cs InternalCloseProcessAsync — replace `openRevision != _openRevision` with `openRevision == 0`
		// → RED in both destroy modes (active hierarchy expected True, but was False). 2026-12-23
		public IEnumerator Reopen_DuringDelayedClose_KeepsTheSamePresenterVisible(
			[ValueSource(nameof(_destroyOnCloseCases))] bool destroy)
		{
			var previousTimeScale = Time.timeScale;
			Time.timeScale = 1f;
			try
			{
				TestTimeDelayPresenter presenter = null;
				yield return _service.LoadUiAsync<TestTimeDelayPresenter>().ToCoroutine(value => presenter = value);
				presenter.DelayFeature.SetDelays(openSeconds: 0f, closeSeconds: 0.5f);
				yield return _service.OpenUiAsync<TestTimeDelayPresenter>().ToCoroutine();
				yield return presenter.OpenTransitionTask.ToCoroutine();

				_service.CloseUi<TestTimeDelayPresenter>(destroy);
				var oldClose = presenter.CloseTransitionTask;
				var oldFeatureClose = presenter.DelayFeature.CloseTransitionTask;
				Assert.AreEqual(UniTaskStatus.Pending, oldClose.Status, "Reopen must race an in-flight close.");
				Assert.AreEqual(UniTaskStatus.Pending, oldFeatureClose.Status);
				var reopen = _service.OpenUiAsync<TestTimeDelayPresenter>();
				TestTimeDelayPresenter reopened = null;
				yield return reopen.ToCoroutine(value => reopened = value);

				var reopenedTransition = reopened.OpenTransitionTask;
				var deadline = Time.realtimeSinceStartupAsDouble + 5d;
				yield return new WaitUntil(() => Time.realtimeSinceStartupAsDouble >= deadline ||
					(oldClose.Status.IsCompleted() && oldFeatureClose.Status.IsCompleted() &&
					reopenedTransition.Status.IsCompleted()));
				Assert.IsTrue(oldClose.Status.IsCompleted(), "The superseded close task must settle.");
				Assert.IsTrue(oldFeatureClose.Status.IsCompleted(), "The old feature delay must settle before checking visibility.");
				Assert.AreEqual(UniTaskStatus.Succeeded, reopenedTransition.Status);

				Assert.IsTrue(reopened != null && reopened.gameObject.activeInHierarchy,
					"The superseded close must not disable or destroy the reopened presenter.");
				Assert.AreSame(presenter, reopened);
				Assert.AreSame(reopened, _service.GetUi<TestTimeDelayPresenter>());
				CollectionAssert.AreEqual(new[] { UiInstanceId.Named(typeof(TestTimeDelayPresenter), "delay_presenter") },
					_service.VisiblePresenters);
				Assert.AreEqual(1, _mockLoader.InstantiateCallCount);
				Assert.AreEqual(0, _mockLoader.UnloadCallCount);
				Assert.IsFalse(reopened.WasCloseTransitionCompleted, "A superseded transition must not publish the close hook.");
			}
			finally
			{
				Time.timeScale = previousTimeScale;
			}
		}

		[UnityTest, Timeout(10000)]
		// ADMIT: TimeDelayFeature open and close delays must each settle the task created by that invocation.
		// RCR: TimeDelayFeature.cs OpenWithDelayAsync — restore 82db5fd implementation
		// → RED (first open delay expected Succeeded, was Pending). 2026-12-25
		// RCR: TimeDelayFeature.cs CloseWithDelayAsync — restore 82db5fd implementation
		// → RED (first close delay expected Succeeded, was Pending). 2026-12-25
		public IEnumerator TransitionTask_OverlappingDelays_SettlesEachInvocationIndependently(
			[ValueSource(nameof(_openingCases))] bool opening)
		{
			TestTimeDelayPresenter presenter = null;
			yield return _service.LoadUiAsync<TestTimeDelayPresenter>().ToCoroutine(value => presenter = value);
			var feature = presenter.DelayFeature;
			feature.SetDelays(0f, 0f);
			yield return _service.OpenUiAsync<TestTimeDelayPresenter>().ToCoroutine();

			yield return DelayTransitionAssertions.SettleSeparately(seconds =>
			{
				feature.SetDelays(seconds, seconds);
				if (opening)
				{
					feature.OnPresenterOpened();
				}
				else
				{
					feature.OnPresenterClosing();
				}
			}, () => opening ? feature.OpenTransitionTask : feature.CloseTransitionTask);
		}

		[UnityTest]
		// ADMIT: exercises TimeDelayFeature.OpenTransitionTask completing once UiService's load-and-open path has run; no unique one-line pin.
		// RCR: no isolated mutation - reddens under OpenUiAsync_NotLoaded_LoadsAndOpens's mutation (radius 78, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator TimeDelayFeature_OpenTransitionTask_IsValid()
		{
			// Act
			var task = _service.OpenUiAsync(typeof(TestTimeDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestTimeDelayPresenter;

			// Assert - Feature's task should be valid via ITransitionFeature
			var transitionFeature = presenter.DelayFeature as ITransitionFeature;
			Assert.IsNotNull(transitionFeature);
			
			var delayTask = transitionFeature.OpenTransitionTask;
			
			// Wait for completion
			yield return delayTask.ToCoroutine();
			Assert.IsTrue(delayTask.Status.IsCompleted());
		}

		[UnityTest]
		// ADMIT: exercises UiPresenter.InternalOpenProcessAsync's completion path when TimeDelayFeature's `if (_openDelayInSeconds > 0)` is false; no unique one-line pin.
		// RCR: no isolated mutation - reddens under OpenTransitionCompleted_AlwaysCalled's mutation (radius 11, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator TimeDelayFeature_ZeroDelay_CompletesImmediately()
		{
			// Arrange - Create presenter with zero delay
			_mockLoader.RegisterPrefab<TestZeroDelayPresenter>("zero_delay");
			_service.AddUiConfig(TestHelpers.CreateTestConfig(typeof(TestZeroDelayPresenter), "zero_delay", 0));

			// Act
			var task = _service.OpenUiAsync(typeof(TestZeroDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestZeroDelayPresenter;
			
			// Wait for open transition
			yield return presenter.OpenTransitionTask.ToCoroutine();

			// Assert
			Assert.IsTrue(presenter.WasOpenTransitionCompleted);
		}

		[UnityTest]
		// ADMIT: exercises UiPresenter.WaitForOpenTransitionsAsync awaiting TimeDelayFeature's own OpenTransitionTask; no unique one-line pin.
		// RCR: no isolated mutation - reddens under OpenTransitionCompleted_AlwaysCalled's mutation (radius 11, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator TimeDelayFeature_PresenterAwaitsFeatureTask()
		{
			// Act
			var task = _service.OpenUiAsync(typeof(TestTimeDelayPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestTimeDelayPresenter;

			// Before feature completes, transition shouldn't be marked complete
			// (this depends on timing, but with 0.1s delay we should catch it)
			var featureTask = (presenter.DelayFeature as ITransitionFeature).OpenTransitionTask;
			
			// Wait for feature and presenter to both complete
			yield return UniTask.WhenAll(featureTask, presenter.OpenTransitionTask).ToCoroutine();

			// Assert - Presenter's transition completed after feature
			Assert.IsTrue(presenter.WasOpenTransitionCompleted);
		}

		[UnityTest]
		// ADMIT: TimeDelayFeature.OpenWithDelayAsync must call OnOpenStarted before awaiting the delay — subclasses
		// kick off their visuals from that hook, and the delay is meaningless without it.
		// RCR: TimeDelayFeature.cs OpenWithDelayAsync — comment out `OnOpenStarted();` → RED (3 recorded hooks,
		// expected 4; CollectionAssert reports the missing "OnOpenStarted"). 2026-08-02
		public IEnumerator TimeDelayFeature_LifecycleHooks_FireInOrderForOpenAndClose()
		{
			_mockLoader.RegisterPrefab<TestTrackingTimeDelayPresenter>("tracking_time_delay_presenter");
			_service.AddUiConfig(TestHelpers.CreateTestConfig(typeof(TestTrackingTimeDelayPresenter), "tracking_time_delay_presenter", 0));

			var openTask = _service.OpenUiAsync(typeof(TestTrackingTimeDelayPresenter));
			yield return openTask.ToCoroutine();
			var presenter = openTask.GetAwaiter().GetResult() as TestTrackingTimeDelayPresenter;
			yield return presenter.OpenTransitionTask.ToCoroutine();

			_service.CloseUi(typeof(TestTrackingTimeDelayPresenter));
			yield return presenter.CloseTransitionTask.ToCoroutine();

			var hooks = presenter.DelayFeature.RecordedHookOrder;
			Assert.AreEqual(4, hooks.Count, "Expected all 4 lifecycle hooks to fire across open + close");
			CollectionAssert.AreEqual(
				new[] { "OnOpenStarted", "OnOpenedCompleted", "OnCloseStarted", "OnClosedCompleted" },
				hooks,
				"Open hooks must fire in order before close hooks; close hooks must fire after CloseTransitionTask completes");
		}
	}

	internal static class DelayTransitionAssertions
	{
		internal static IEnumerator SettleSeparately(Action<float> start, Func<UniTask> getCurrentTask)
		{
			var previousTimeScale = Time.timeScale;
			var previousCaptureDeltaTime = Time.captureDeltaTime;
			Time.timeScale = 1f;
			Time.captureDeltaTime = 0.03125f;
			try
			{
				start(0.125f);
				var first = getCurrentTask();
				start(1f);
				var second = getCurrentTask();

				Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
				Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

				var deadline = Time.realtimeSinceStartupAsDouble + 5d;
				yield return new WaitUntil(() => first.Status.IsCompleted() || second.Status.IsCompleted() ||
					Time.realtimeSinceStartupAsDouble >= deadline);

				Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Succeeded), "The short transition should settle its own task.");
				Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending), "The longer transition should still be pending.");

				yield return new WaitUntil(() => second.Status.IsCompleted() || Time.realtimeSinceStartupAsDouble >= deadline);
				Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Succeeded));
			}
			finally
			{
				Time.captureDeltaTime = previousCaptureDeltaTime;
				Time.timeScale = previousTimeScale;
			}
		}
	}
}
