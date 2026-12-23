using Cysharp.Threading.Tasks;
using System.Threading;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;

// ReSharper disable CheckNamespace

namespace GameLovers.UiService
{
	/// <inheritdoc />
	public class AddressablesUiAssetLoader : IUiAssetLoader
	{
		/// <inheritdoc />
		public async UniTask<GameObject> InstantiatePrefab(UiConfig config, Transform parent, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var operation = Addressables.InstantiateAsync(config.Address, new InstantiationParameters(parent, false));

			try
			{
				if (config.LoadSynchronously)
				{
					operation.WaitForCompletion();
				}
				else
				{
					await operation.ToUniTask(cancellationToken: cancellationToken);
				}

				cancellationToken.ThrowIfCancellationRequested();
				if (operation.Status != AsyncOperationStatus.Succeeded)
				{
					throw operation.OperationException;
				}

				return operation.Result;
			}
			catch
			{
				// Release the handle even if Addressables is still completing the instance.
				Addressables.ReleaseInstance(operation);
				throw;
			}
		}

		/// <inheritdoc />
		public void UnloadAsset(GameObject asset)
		{
			Addressables.ReleaseInstance(asset);
		}
	}
}