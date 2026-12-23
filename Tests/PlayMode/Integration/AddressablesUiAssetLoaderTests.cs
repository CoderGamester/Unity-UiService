using System;
using System.Collections;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
#endif

namespace GameLovers.UiService.Tests.PlayMode
{
	/// <summary>
	/// Verifies Addressables load failures and ownership through cancellation and unload.
	/// </summary>
	[TestFixture]
	public class AddressablesUiAssetLoaderTests
	{
		private const string UnknownAddress = "gamelovers_uiservice_tests_definitely_unresolvable_address_42";
#if UNITY_EDITOR
		private const string MissingRuntimeDataPath = "<unset>";
#endif

		private AddressablesUiAssetLoader _loader;
		private GameObject _parent;
		private GameObject _prefab;
		private ResourceLocationMap _locator;
		private DeferredPrefabProvider _provider;

		[SetUp]
		public void Setup()
		{
			_loader = new AddressablesUiAssetLoader();
			_parent = new GameObject("AddressablesUiAssetLoaderTests_Parent");
			_prefab = null;
			_locator = null;
			_provider = null;
		}

		[UnitySetUp]
		public IEnumerator InitializeAddressables()
		{
			if (Addressables.InstanceProvider != null)
			{
				yield break;
			}

			AsyncOperationHandle<IResourceLocator> initialization = default;
#if UNITY_EDITOR
			const string runtimeDataKey = Addressables.kAddressablesRuntimeDataPath;
			var sessionPath = SessionState.GetString(runtimeDataKey, MissingRuntimeDataPath);
			var playerPath = PlayerPrefs.GetString(runtimeDataKey, MissingRuntimeDataPath);
			var hasSessionPath = CanLoadRuntimeData(sessionPath);
			var hasPlayerPath = CanLoadRuntimeData(playerPath);
			var temporaryFolder = string.Empty;
#endif
			try
			{
#if UNITY_EDITOR
				var runtimeDataPath = Path.Combine(Addressables.RuntimePath, "settings.json");
				if (hasSessionPath)
				{
					runtimeDataPath = sessionPath;
				}
				else if (hasPlayerPath)
				{
					runtimeDataPath = playerPath;
				}
				else if (!File.Exists(runtimeDataPath))
				{
					var folderName = $"{nameof(AddressablesUiAssetLoaderTests)}_{Guid.NewGuid():N}";
					temporaryFolder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", folderName));
					Assert.That(temporaryFolder, Is.Not.Empty);
					var settingsName = nameof(AddressableAssetSettings);
					var settings = AddressableAssetSettings.Create(temporaryFolder, settingsName, false, false);
					var settingsPath = $"{temporaryFolder}/{settingsName}.asset";
					AssetDatabase.CreateAsset(settings, settingsPath);
					runtimeDataPath = $"GUID:{AssetDatabase.AssetPathToGUID(settingsPath)}";
				}

				// Addressables 2.x and 4.x read the runtime data path from different stores.
				if (!hasSessionPath)
				{
					SessionState.SetString(runtimeDataKey, runtimeDataPath);
				}

				if (!hasPlayerPath)
				{
					PlayerPrefs.SetString(runtimeDataKey, runtimeDataPath);
				}
#endif
				initialization = Addressables.InitializeAsync(false);
				yield return initialization;
				Assert.That(initialization.Status, Is.EqualTo(AsyncOperationStatus.Succeeded),
					initialization.OperationException?.ToString());
				Assert.That(Addressables.InstanceProvider, Is.Not.Null);
			}
			finally
			{
#if UNITY_EDITOR
				if (!hasSessionPath)
				{
					SessionState.EraseString(runtimeDataKey);
					if (sessionPath != MissingRuntimeDataPath)
					{
						SessionState.SetString(runtimeDataKey, sessionPath);
					}
				}

				if (!hasPlayerPath)
				{
					PlayerPrefs.DeleteKey(runtimeDataKey);
					if (playerPath != MissingRuntimeDataPath)
					{
						PlayerPrefs.SetString(runtimeDataKey, playerPath);
					}
				}

				if (temporaryFolder.Length != 0)
				{
					if (initialization.IsValid() && initialization.Result != null)
					{
						Addressables.RemoveResourceLocator(initialization.Result);
					}

					AssetDatabase.DeleteAsset(temporaryFolder);
				}
#endif
				if (initialization.IsValid())
				{
					Addressables.Release(initialization);
				}
			}
		}

		[UnityTearDown]
		public IEnumerator TearDown()
		{
			// Safety net: restore strict log-assertion in case a failed assertion above skipped past the
			// explicit reset line inside the test body.
			LogAssert.ignoreFailingMessages = false;

			if (_provider != null)
			{
				_provider.Complete(_prefab);
				yield return null;
				yield return null;

				for (var i = _parent.transform.childCount - 1; i >= 0; i--)
				{
					Addressables.ReleaseInstance(_parent.transform.GetChild(i).gameObject);
				}

				Addressables.RemoveResourceLocator(_locator);
				Addressables.ResourceManager.ResourceProviders.Remove(_provider);
				UnityEngine.Object.DestroyImmediate(_prefab);
			}

			if (_parent != null)
			{
				UnityEngine.Object.DestroyImmediate(_parent);
			}
		}

		[UnityTest]
		// ADMIT: AddressablesUiAssetLoader.InstantiatePrefab owns whether a request reaches Addressables.
		// RCR: AddressablesUiAssetLoader.cs InstantiatePrefab — remove the entry token check → RED
		// (a pre-canceled request acquired a resource). 2026-12-23
		public IEnumerator InstantiatePrefab_PreCanceledToken_DoesNotRequestResource()
		{
			RegisterDeferredPrefab();
			using var cancellation = new CancellationTokenSource();
			cancellation.Cancel();

			yield return UniTask.ToCoroutine(async () =>
			{
				var pending = _loader.InstantiatePrefab(CreateConfig(), _parent.transform, cancellation.Token);
				await AwaitCondition(() => pending.Status.IsCompleted(), "The canceled request did not settle.");

				Assert.That(await WasCanceled(pending), Is.True);
				Assert.That(_provider.RequestCount, Is.Zero, "A pre-canceled request acquired an Addressables resource.");
			});
		}

		[UnityTest]
		// ADMIT: AddressablesUiAssetLoader.InstantiatePrefab owns the canceled instantiate handle.
		// RCR: AddressablesUiAssetLoader.cs InstantiatePrefab — omit the failure-path handle release → RED
		// (the canceled operation retained its resource). 2026-12-23
		public IEnumerator InstantiatePrefab_CanceledDuringLoad_ReleasesResourceAndInstance()
		{
			RegisterDeferredPrefab();
			using var cancellation = new CancellationTokenSource();

			yield return UniTask.ToCoroutine(async () =>
			{
				var pending = _loader.InstantiatePrefab(CreateConfig(), _parent.transform, cancellation.Token);
				await AwaitCondition(() => _provider.HasPendingRequest, "Addressables did not start the controlled load.");
				cancellation.Cancel();
				await AwaitCondition(() => pending.Status.IsCompleted(), "Cancellation waited for the provider to finish.");
				Assert.That(await WasCanceled(pending), Is.True);

				_provider.Complete(_prefab);
				await AwaitCondition(() => _provider.ReleaseCount != 0, "The canceled operation retained its Addressables resource.");
				await UniTask.NextFrame();

				Assert.That(_provider.ReleaseCount, Is.EqualTo(1));
				Assert.That(_parent.transform.childCount, Is.Zero, "An instance from the canceled load remains parented.");
			});
		}

		[UnityTest]
		// ADMIT: AddressablesUiAssetLoader.UnloadAsset releases ownership of successful instances.
		// RCR: AddressablesUiAssetLoader.cs UnloadAsset — omit ReleaseInstance → RED
		// (unloading retained the Addressables resource). 2026-12-23
		public IEnumerator InstantiatePrefab_CompletedNormally_RetainsOwnershipUntilUnload()
		{
			RegisterDeferredPrefab();

			yield return UniTask.ToCoroutine(async () =>
			{
				var pending = _loader.InstantiatePrefab(CreateConfig(), _parent.transform);
				await AwaitCondition(() => _provider.HasPendingRequest, "Addressables did not start the controlled load.");
				_provider.Complete(_prefab);
				var instance = await pending;

				Assert.That(instance.transform.parent, Is.EqualTo(_parent.transform));
				Assert.That(_provider.ReleaseCount, Is.Zero);

				_loader.UnloadAsset(instance);
				await AwaitCondition(() => _provider.ReleaseCount != 0, "Unloading the instance retained its Addressables resource.");
				await UniTask.NextFrame();

				Assert.That(_provider.ReleaseCount, Is.EqualTo(1));
				Assert.That(instance == null, Is.True, "Unloading did not destroy the instance.");
			});
		}

		[UnityTest]
		// ADMIT: UiService.Dispose owns cancellation of in-flight Addressables loads.
		// RCR: UiService.cs Dispose — omit lifetime cancellation → RED
		// (the pending load did not cancel before the provider completed). 2026-12-23
		public IEnumerator LoadUiAsync_DisposedDuringAddressablesLoad_CancelsAndReleasesResource()
		{
			RegisterDeferredPrefab();
			var config = CreateConfig();
			config.Placement = UiPlacementSpace.FollowTarget;
			var configs = TestHelpers.CreateTestConfigs(config);
			using var service = new UiService(_loader);
			service.Init(configs);
			UnityEngine.Object.DestroyImmediate(configs);

			yield return UniTask.ToCoroutine(async () =>
			{
				var pending = service.LoadUiAsync(config.UiType, config.Address, _parent.transform, openAfter: true);
				await AwaitCondition(() => _provider.HasPendingRequest, "Addressables did not start the controlled load.");
				service.Dispose();

				var finishedBeforeProvider = false;
				for (var i = 0; i < 10; i++)
				{
					await UniTask.NextFrame();
					finishedBeforeProvider = pending.Status.IsCompleted();
					if (finishedBeforeProvider)
					{
						break;
					}
				}

				_provider.Complete(_prefab);
				await AwaitCondition(() => pending.Status.IsCompleted(), "The pending service load did not settle.");
				var wasCanceled = await WasCanceled(pending);

				Assert.That(finishedBeforeProvider, Is.True, "Disposing the service did not cancel its pending Addressables load.");
				Assert.That(wasCanceled, Is.True);
				await AwaitCondition(() => _provider.ReleaseCount != 0, "Disposal retained the Addressables resource.");
				await UniTask.NextFrame();

				Assert.That(_provider.ReleaseCount, Is.EqualTo(1));
				Assert.That(_parent.transform.childCount, Is.Zero);
				Assert.That(service.GetLoadedPresenters(), Is.Empty);
			});
		}

		[UnityTest]
		// ADMIT: AddressablesUiAssetLoader.InstantiatePrefab throws operation.OperationException on failure with
		// no null guard, and no test exercised the unknown-address path (an OPEN Coverage Register row).
		// RCR: AddressablesUiAssetLoader.cs InstantiatePrefab — change `throw operation.OperationException;` to
		// `return null;` → RED (`thrown` stays null). A bare `throw null` is unreachable here: AsyncOperationBase
		// .Complete always substitutes a synthetic OperationException when the given one is null or empty, so this
		// pins the existing safe behaviour rather than a live bug. 2026-08-01
		public IEnumerator InstantiatePrefab_UnknownAddress_ThrowsWithDiagnosableException()
		{
			// Arrange
			var config = new UiConfig { Address = UnknownAddress, UiType = typeof(UiPresenter) };
			Exception thrown = null;

			// Addressables logs its own [Error] the moment the key fails to resolve, independent of
			// whatever the caller does with the thrown exception — and it does so as a variable, versioned
			// number of chained messages (observed: both a raw InvalidKeyException line AND a wrapping
			// "ChainOperation failed because dependent operation failed ..." line for the SAME failure).
			// Pinning the exact count/wording of a third-party package's own internal error-channel logging
			// is fragile and not the point of this test — what this test actually asserts is the exception
			// this package's own InstantiatePrefab throws (below), so the Addressables-internal noise is
			// suppressed for the duration of the Act rather than pinned message-by-message.
			LogAssert.ignoreFailingMessages = true;

			// Act — await the faulted UniTask directly inside a try/catch so the exception is fully
			// observed through the awaiter before it returns. The `task.ToCoroutine(resultHandler,
			// exceptionHandler)` overload does NOT reliably mark a UniTask<T>'s fault as observed: the
			// underlying UniTaskCompletionSource's ExceptionHolder can still be collected and finalized
			// on the GC finalizer thread, whose finalizer calls UniTaskScheduler.PublishUnobservedTaskException
			// -> Debug.LogException from a background thread. Unity's native logging path is not safe to
			// call from there for an Addressables OperationException specifically, and crashes the whole
			// batchmode process (SIGABRT, "BUG_IN_CLIENT_OF_LIBMALLOC_POINTER_BEING_FREED_WAS_NOT_ALLOCATED")
			// instead of failing the test. Directly awaiting consumes the exception synchronously on the
			// main thread, so the finalizer never has anything unobserved left to report.
			yield return UniTask.ToCoroutine(async () =>
			{
				try
				{
					await _loader.InstantiatePrefab(config, _parent.transform);
				}
				catch (Exception ex)
				{
					thrown = ex;
				}
			});

			LogAssert.ignoreFailingMessages = false;

			// Assert - some exception was thrown, and somewhere in its cause chain the message names the
			// unresolved address so the failure is diagnosable rather than a bare, unhelpful crash. Addressables
			// wraps the underlying failure in a ChainOperation "dependent operation failed" OperationException
			// (Library/PackageCache/com.unity.addressables/Runtime/ResourceManager/AsyncOperations/
			// ChainOperation.cs:76,202 — `new OperationException("ChainOperation failed...", x.OperationException)`)
			// whose OWN message does not mention the address; the address lives on the wrapped InnerException.
			// Walking the chain rather than asserting a fixed depth is robust to Addressables adding or removing
			// a wrapping layer in a future version.
			Assert.IsNotNull(thrown, "Instantiating an unresolvable Addressables key should throw.");

			var diagnosable = false;
			for (var ex = thrown; ex != null; ex = ex.InnerException)
			{
				if (ex.Message.Contains(UnknownAddress))
				{
					diagnosable = true;
					break;
				}
			}

			Assert.IsTrue(diagnosable, $"Expected the unresolved address to appear somewhere in the exception " +
				$"cause chain. Top-level message was: \"{thrown.Message}\"");
		}

#if UNITY_EDITOR
		private static bool CanLoadRuntimeData(string path)
		{
			if (path.StartsWith("GUID:", StringComparison.Ordinal))
			{
				var assetPath = AssetDatabase.GUIDToAssetPath(path.Substring("GUID:".Length));
				return assetPath.Length != 0 && AssetDatabase.LoadAssetAtPath<AddressableAssetSettings>(assetPath) != null;
			}

			var resolvedPath = Addressables.ResolveInternalId(path);
			return Uri.TryCreate(resolvedPath, UriKind.Absolute, out var uri)
				? !uri.IsFile || File.Exists(uri.LocalPath)
				: File.Exists(resolvedPath);
		}
#endif

		private void RegisterDeferredPrefab()
		{
			var address = Guid.NewGuid().ToString();
			_prefab = TestHelpers.CreateTestPresenterPrefab<TestUiPresenter>("DeferredUiPrefab");
			_provider = new DeferredPrefabProvider();
			_provider.Initialize(address, null);
			_locator = new ResourceLocationMap(address);
			_locator.Add(address, new ResourceLocationBase(address, address, _provider.ProviderId, typeof(GameObject)));
			Addressables.ResourceManager.ResourceProviders.Add(_provider);
			Addressables.AddResourceLocator(_locator);
		}

		private UiConfig CreateConfig()
		{
			return TestHelpers.CreateTestConfig(typeof(TestUiPresenter), _locator.LocatorId);
		}

		private static async UniTask AwaitCondition(Func<bool> condition, string message)
		{
			var deadline = Time.realtimeSinceStartupAsDouble + 2;
			while (!condition() && Time.realtimeSinceStartupAsDouble < deadline)
			{
				await UniTask.NextFrame();
			}

			Assert.That(condition(), Is.True, message);
		}

		private static async UniTask<bool> WasCanceled<T>(UniTask<T> pending)
		{
			try
			{
				await pending;
				return false;
			}
			catch (OperationCanceledException)
			{
				return true;
			}
		}

		private sealed class DeferredPrefabProvider : ResourceProviderBase
		{
			private ProvideHandle _request;

			public int RequestCount { get; private set; }
			public int ReleaseCount { get; private set; }
			public bool HasPendingRequest { get; private set; }

			public override Type GetDefaultType(IResourceLocation location)
			{
				return typeof(GameObject);
			}

			public override void Provide(ProvideHandle provideHandle)
			{
				RequestCount++;
				_request = provideHandle;
				HasPendingRequest = true;
			}

			public override void Release(IResourceLocation location, object obj)
			{
				ReleaseCount++;
			}

			public void Complete(GameObject prefab)
			{
				if (!HasPendingRequest)
				{
					return;
				}

				HasPendingRequest = false;
				_request.Complete(prefab, true, null);
			}
		}
	}
}
