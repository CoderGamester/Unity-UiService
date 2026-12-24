using System.Collections;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace GameLovers.UiService.Tests.PlayMode
{
	[TestFixture]
	public class UiToolkitPresenterFeatureTests
	{
		private MockAssetLoader _mockLoader;
		private UiService _service;
		private PanelSettings _sharedPanelSettings;
		private ThemeStyleSheet _sharedTheme;

		[SetUp]
		public void Setup()
		{
			_mockLoader = new MockAssetLoader();
			_mockLoader.RegisterPrefab<TestUiToolkitPresenter>("uitoolkit_presenter");

			_service = new UiService(_mockLoader);

			var configs = TestHelpers.CreateTestConfigs(
				TestHelpers.CreateTestConfig(typeof(TestUiToolkitPresenter), "uitoolkit_presenter", 0)
			);
			_service.Init(configs);
		}

		[TearDown]
		public void TearDown()
		{
			_service?.Dispose();
			_mockLoader?.Cleanup();
			if (_sharedPanelSettings != null)
			{
				Object.DestroyImmediate(_sharedPanelSettings);
			}

			if (_sharedTheme != null)
			{
				Object.DestroyImmediate(_sharedTheme);
			}
		}

		[UnityTest]
		// ADMIT: UiToolkitPresenterFeature.Document must surface the serialized UIDocument; every
		// Root/PanelSettings read and the sortingOrder wiring go through it.
		// RCR: UiToolkitPresenterFeature.cs Document - `=> _document` -> `=> null` -> RED
		// (Assert.IsNotNull fails). Root reads the field directly, so it stays green.
		public IEnumerator UiToolkitFeature_Document_IsAssigned()
		{
			var task = _service.LoadUiAsync(typeof(TestUiToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestUiToolkitPresenter;

			Assert.IsNotNull(presenter);
			Assert.IsNotNull(presenter.ToolkitFeature);
			Assert.IsNotNull(presenter.ToolkitFeature.Document);
		}

		[UnityTest]
		// ADMIT: UiToolkitPresenterFeature.Root must surface the UIDocument's live root; the `?.` makes it
		// unthrowable, so only an identity assertion can see it stop resolving.
		// RCR: UiToolkitPresenterFeature.cs Root - `=> _document?.rootVisualElement` -> `=> null` -> RED
		// (Assert.IsNotNull fails). RegisterPanelCallbacks/TryInvokeListeners also read Root, so the two
		// listener tests redden as collateral. 2026-08-04
		public IEnumerator UiToolkitFeature_Root_ReturnsRootVisualElement()
		{
			// Opened, not merely loaded: UIDocument nulls its rootVisualElement while the GameObject is
			// inactive, which would make the identity assertion below a null-equals-null tautology.
			var task = _service.OpenUiAsync(typeof(TestUiToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestUiToolkitPresenter;

			Assert.IsNotNull(presenter);
			yield return TestHelpers.WaitForPanelAttachment(presenter);

			Assert.IsNotNull(presenter.ToolkitFeature.Root);
			Assert.AreSame(presenter.ToolkitFeature.Document.rootVisualElement, presenter.ToolkitFeature.Root);
		}


		[UnityTest]
		// ADMIT: exercises UiService.GetOrLoadUiAsync's load-then-open path for a prefab carrying two PresenterFeatureBase components; no unique one-line pin.
		// RCR: no isolated mutation - reddens under OpenUiAsync_NotLoaded_LoadsAndOpens's mutation (radius 78, verified).
		// Shared-path coverage, not a duplicate.
		public IEnumerator UiToolkitFeature_WithMultipleFeatures_AllFeaturesWork()
		{
			_mockLoader.RegisterPrefab<TestMultiFeatureToolkitPresenter>("multi_feature");
			_service.AddUiConfig(TestHelpers.CreateTestConfig(typeof(TestMultiFeatureToolkitPresenter), "multi_feature", 0));

			var task = _service.OpenUiAsync(typeof(TestMultiFeatureToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestMultiFeatureToolkitPresenter;

			Assert.IsNotNull(presenter);
			Assert.IsNotNull(presenter.ToolkitFeature);
			Assert.IsNotNull(presenter.DelayFeature);
		}

		[UnityTest]
		// ADMIT: UiToolkitPresenterFeature.AddVisualTreeAttachedListener must register the callback on the
		// _onVisualTreeReady event, or no presenter ever gets a visual-tree-ready notification.
		// RCR: UiToolkitPresenterFeature.cs AddVisualTreeAttachedListener — comment out
		// `_onVisualTreeReady.AddListener(callback);` → RED (SetupCallbackCount never rises above 0). 2026-08-02
		public IEnumerator UiToolkitFeature_ListenerInvokedOnEachOpen()
		{
			var task = _service.OpenUiAsync(typeof(TestUiToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestUiToolkitPresenter;

			yield return TestHelpers.WaitForPanelAttachment(presenter);

			var initialCallbackCount = presenter.SetupCallbackCount;

			_service.CloseUi<TestUiToolkitPresenter>();
			yield return null;

			var reopenTask = _service.OpenUiAsync(typeof(TestUiToolkitPresenter));
			yield return reopenTask.ToCoroutine();

			yield return TestHelpers.WaitForPanelAttachment(presenter);

			Assert.Greater(presenter.SetupCallbackCount, initialCallbackCount);
		}

		[UnityTest]
		// ADMIT: UiToolkitPresenterFeature.RemoveVisualTreeAttachedListener must actually unsubscribe, or a presenter
		// that unregisters still gets called on every reopen and re-queries a stale visual tree.
		// RCR: UiToolkitPresenterFeature.cs RemoveVisualTreeAttachedListener — comment out
		// `_onVisualTreeReady.RemoveListener(callback);` → RED (SetupCallbackCount rises after the reopen). 2026-08-02
		public IEnumerator UiToolkitFeature_RemoveListener_StopsInvocation()
		{
			var task = _service.OpenUiAsync(typeof(TestUiToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestUiToolkitPresenter;

			yield return TestHelpers.WaitForPanelAttachment(presenter);

			presenter.RemoveSetupListener();
			var countAfterRemove = presenter.SetupCallbackCount;

			_service.CloseUi<TestUiToolkitPresenter>();
			yield return null;

			var reopenTask = _service.OpenUiAsync(typeof(TestUiToolkitPresenter));
			yield return reopenTask.ToCoroutine();

			yield return TestHelpers.WaitForPanelAttachment(presenter);

			Assert.AreEqual(countAfterRemove, presenter.SetupCallbackCount);
		}

		[UnityTest]
		// ADMIT: UiToolkitPresenterFeature.AddVisualTreeAttachedListener's null guard must return before the
		// already-attached branch invokes the callback, which would dereference null.
		// RCR: UiToolkitPresenterFeature.cs AddVisualTreeAttachedListener — `if (callback == null)` → `if (false)`
		// → RED (NullReferenceException from `callback(Root)`). Opened, not merely loaded: while the GameObject
		// is inactive `Root?.panel` is null, the invoke branch is unreachable, and the guard is unfalsifiable.
		public IEnumerator AddVisualTreeAttachedListener_NullCallback_NoOpsInsteadOfThrowing()
		{
			var task = _service.OpenUiAsync(typeof(TestUiToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestUiToolkitPresenter;
			Assert.IsNotNull(presenter?.ToolkitFeature);

			yield return TestHelpers.WaitForPanelAttachment(presenter);
			Assert.IsNotNull(presenter.ToolkitFeature.Root?.panel,
				"The panel must be attached, or the guard's invoke branch is unreachable and the test proves nothing.");

			Assert.DoesNotThrow(() => presenter.ToolkitFeature.AddVisualTreeAttachedListener(null));
		}

		[UnityTest]
		// ADMIT: UiToolkitPresenterFeature.RemoveVisualTreeAttachedListener's null guard keeps a defensive unsubscribe
		// of a never-assigned callback from throwing during teardown.
		// RCR: UiToolkitPresenterFeature.cs RemoveVisualTreeAttachedListener — replace `if (callback == null)` with
		// `if (false)` → RED (Assert.DoesNotThrow fails inside UnityEvent.RemoveListener(null)). 2026-08-02
		public IEnumerator RemoveVisualTreeAttachedListener_NullCallback_NoOpsInsteadOfThrowing()
		{
			var task = _service.LoadUiAsync(typeof(TestUiToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestUiToolkitPresenter;
			Assert.IsNotNull(presenter?.ToolkitFeature);

			Assert.DoesNotThrow(() => presenter.ToolkitFeature.RemoveVisualTreeAttachedListener(null));
		}

		[UnityTest]
		// ADMIT: The UIDocument uses the configured layer after the presenter loads.
		// RCR: UiSurfaceResolver.cs method:UiDocumentUiSurface.ApplyOrder — change `_document.sortingOrder = order;`
		// to `// _document.sortingOrder = order;` → RED (Expected: 4, but was 0.0f). 2026-12-24
		public IEnumerator LoadUiAsync_WithUiDocumentPresenter_SetsDocumentSortingOrderToLayer()
		{
			// Arrange - register a second UI Toolkit presenter config on a non-default layer
			_mockLoader.RegisterPrefab<TestMultiFeatureToolkitPresenter>("uitoolkit_layered");
			_service.AddUiConfig(TestHelpers.CreateTestConfig(typeof(TestMultiFeatureToolkitPresenter), "uitoolkit_layered", 4));

			// Act
			var task = _service.LoadUiAsync(typeof(TestMultiFeatureToolkitPresenter));
			yield return task.ToCoroutine();
			var presenter = task.GetAwaiter().GetResult() as TestMultiFeatureToolkitPresenter;

			// Assert
			var document = presenter.GetComponent<UnityEngine.UIElements.UIDocument>();
			Assert.AreEqual(4, document.sortingOrder);
		}

		[UnityTest]
		// ADMIT: Per-document sorting preserves the shared panel and the other document's layer.
		// RCR: UiSurfaceResolver.cs method:UiDocumentUiSurface.ApplyOrder — change `_document.sortingOrder = order;`
		// to `if (_document.panelSettings != null) _document.panelSettings = UnityEngine.Object.Instantiate(_document.panelSettings);
		// _document.sortingOrder = order;`
		// → RED (First UIDocument keeps the shared PanelSettings). 2026-12-24
		public IEnumerator OpenUiAsync_SharedPanelSettings_PreservesPanelAndIndependentOrderAcrossReopen()
		{
			const int PanelOrder = 19;
			const int FirstLayer = 2;
			const int SecondLayer = 7;

			_sharedTheme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
			_sharedPanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
			_sharedPanelSettings.themeStyleSheet = _sharedTheme;
			_sharedPanelSettings.sortingOrder = PanelOrder;

			RegisterToolkitPresenter<TestUiPresenter>("shared_panel_first", FirstLayer);
			RegisterToolkitPresenter<TestLayerUiPresenter>("shared_panel_second", SecondLayer);

			var firstOpen = _service.OpenUiAsync<TestUiPresenter>();
			yield return firstOpen.ToCoroutine();
			var first = firstOpen.GetAwaiter().GetResult().GetComponent<UiToolkitPresenterFeature>();
			yield return TestHelpers.WaitForPanelAttachment(first.Document);

			var panel = first.Root.panel;
			Assert.AreSame(_sharedPanelSettings, first.PanelSettings, "First UIDocument keeps the shared PanelSettings");
			Assert.AreEqual(FirstLayer, first.Document.sortingOrder);
			Assert.AreEqual(PanelOrder, _sharedPanelSettings.sortingOrder);

			var secondOpen = _service.OpenUiAsync<TestLayerUiPresenter>();
			yield return secondOpen.ToCoroutine();
			var secondPresenter = secondOpen.GetAwaiter().GetResult();
			var second = secondPresenter.GetComponent<UiToolkitPresenterFeature>();
			yield return TestHelpers.WaitForPanelAttachment(second.Document);

			Assert.AreSame(_sharedPanelSettings, first.PanelSettings);
			Assert.AreSame(_sharedPanelSettings, second.PanelSettings);
			Assert.AreSame(panel, first.Root.panel);
			Assert.AreSame(panel, second.Root.panel);
			Assert.AreEqual(FirstLayer, first.Document.sortingOrder);
			Assert.AreEqual(SecondLayer, second.Document.sortingOrder);
			Assert.AreEqual(PanelOrder, _sharedPanelSettings.sortingOrder);

			_service.CloseUi(secondPresenter);
			yield return secondPresenter.CloseTransitionTask.ToCoroutine();
			Assert.IsFalse(secondPresenter.IsOpen);
			Assert.IsNull(second.Root?.panel);
			Assert.AreSame(panel, first.Root.panel);

			var reopen = _service.OpenUiAsync<TestLayerUiPresenter>();
			yield return reopen.ToCoroutine();
			Assert.AreSame(secondPresenter, reopen.GetAwaiter().GetResult());
			yield return TestHelpers.WaitForPanelAttachment(second.Document);

			Assert.AreSame(_sharedPanelSettings, first.PanelSettings);
			Assert.AreSame(_sharedPanelSettings, second.PanelSettings);
			Assert.AreSame(panel, first.Root.panel);
			Assert.AreSame(panel, second.Root.panel);
			Assert.AreEqual(FirstLayer, first.Document.sortingOrder);
			Assert.AreEqual(SecondLayer, second.Document.sortingOrder);
			Assert.AreEqual(PanelOrder, _sharedPanelSettings.sortingOrder);
		}

		private void RegisterToolkitPresenter<T>(string address, int layer) where T : UiPresenter
		{
			var prefab = new GameObject(address);
			prefab.SetActive(false);
			_mockLoader.RegisterPrefab(address, prefab);

			var document = prefab.AddComponent<UIDocument>();
			document.panelSettings = _sharedPanelSettings;
			prefab.AddComponent<UiToolkitPresenterFeature>().SetDocument(document);
			prefab.AddComponent<T>();
			_service.AddUiConfig(TestHelpers.CreateTestConfig(typeof(T), address, layer));
		}
	}
}
