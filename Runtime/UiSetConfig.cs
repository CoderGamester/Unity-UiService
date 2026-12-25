using System;
using System.Collections.Generic;
using UnityEngine;

// ReSharper disable CheckNamespace

namespace GameLovers.UiService
{
	/// <summary>Groups presenter instances that can be loaded, opened, or closed together.</summary>
	public struct UiSetConfig
	{
		/// <summary>The ID used to look up this set in <see cref="IUiService.UiSets"/>.</summary>
		public int SetId;

		/// <summary>The presenter instance IDs in the order used to start set operations.</summary>
		public UiInstanceId[] UiInstanceIds;
	}

	/// <summary>Stores a presenter type name and optional instance address in a UI set asset.</summary>
	[Serializable]
	public struct UiSetEntry
	{
		/// <summary>
		/// The AssemblyQualifiedName of the UI presenter type
		/// </summary>
		public string UiTypeName;
		
		/// <summary>
		/// Optional instance address for multi-instance support. Empty string means default instance.
		/// </summary>
		public string InstanceAddress;
		
		/// <summary>
		/// Resolves this entry to a runtime id. Returns <c>default</c> and logs a warning when
		/// <see cref="UiTypeName"/> no longer resolves, so a renamed presenter degrades instead of throwing.
		/// </summary>
		public UiInstanceId ToUiInstanceId()
		{
			var type = Type.GetType(UiTypeName);
			if (type == null)
			{
				Debug.LogWarning($"Could not find type: {UiTypeName}");
				return default;
			}
			return new UiInstanceId(type, string.IsNullOrEmpty(InstanceAddress) ? null : InstanceAddress);
		}
		
		/// <summary>
		/// Flattens a runtime id for serialization, storing the presenter by assembly-qualified name.
		/// </summary>
		public static UiSetEntry FromUiInstanceId(UiInstanceId instanceId)
		{
			return new UiSetEntry
			{
				UiTypeName = instanceId.PresenterType.AssemblyQualifiedName,
				InstanceAddress = instanceId.InstanceAddress ?? string.Empty
			};
		}
	}

	/// <summary>The asset representation of a UI set with presenter type names.</summary>
	[Serializable]
	public struct UiSetConfigSerializable
	{
		public int SetId;
		public List<UiSetEntry> UiEntries;

		/// <summary>
		/// Converts a stored set to runtime IDs, logging and skipping unresolvable presenter types.
		/// </summary>
		public static UiSetConfig ToUiSetConfig(UiSetConfigSerializable serializable)
		{
			var instanceIds = new List<UiInstanceId>();
			
			if (serializable.UiEntries != null)
			{
				foreach (var entry in serializable.UiEntries)
				{
					var instanceId = entry.ToUiInstanceId();
					if (instanceId.PresenterType != null)
					{
						instanceIds.Add(instanceId);
					}
				}
			}
			
			return new UiSetConfig 
			{ 
				SetId = serializable.SetId, 
				UiInstanceIds = instanceIds.ToArray()
			};
		}

		/// <summary>
		/// Flattens a set for serialization, skipping ids that carry no presenter type.
		/// </summary>
		public static UiSetConfigSerializable FromUiSetConfig(UiSetConfig config)
		{
			var entries = new List<UiSetEntry>();
			
			if (config.UiInstanceIds != null)
			{
				foreach (var instanceId in config.UiInstanceIds)
				{
					if (instanceId.PresenterType != null)
					{
						entries.Add(UiSetEntry.FromUiInstanceId(instanceId));
					}
				}
			}
			
			return new UiSetConfigSerializable 
			{ 
				SetId = config.SetId, 
				UiEntries = entries 
			};
		}
	}
}