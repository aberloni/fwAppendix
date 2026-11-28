using UnityEngine;
using UnityEngine.SceneManagement;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;


#if UNITY_EDITOR
using UnityEditor;
#endif

namespace fwp.scenes
{
	public struct SceneAssoc
	{
		public string path;
		public Scene handle;
	}

	/// <summary>
	/// multi layering scenes around a UID
	/// group of scenes[] associated to a specific UID
	/// 
	/// CONTEXT = GROUP_SCENETTE{_LAYER}
	/// 
	/// </summary>
	public class SceneProfil
	{
		/// <summary>
		/// externaly activated when needed
		/// </summary>
		static public bool verbose = false;

		/// <summary>
		/// {group}_scenette_layer
		/// </summary>
		public string Group
		{
			private set;
			get;
		}

		/// <summary>
		/// group_{scenette}_layer
		/// </summary>
		public string Scenette
		{
			private set;
			get;
		}

		string _profilDefaultScenePath; // path to first scene found
		public string PingScenePath => _profilDefaultScenePath;

		string _profilPath; // Assets/path/to/profil/scenes
		public string ParentPath => _profilPath;

		// GROUP_SCENE
		public string Context
		{
			private set;
			get;
		}

#if UNITY_EDITOR
		public Scene ContextScene
		{
			get
			{
				if (EditorPresence)
				{
					return SceneManager.GetSceneByName(Context);
				}
				return default(Scene);
			}
		}

		public bool EditorPresence => SceneTools.isEditorSceneLoaded(Context);
#endif

		bool _dirty = false;

		//these are only scene names (no ext, no path)

		/// <summary>
		/// all scenes linked to this profil
		/// </summary>
		public List<SceneProfilTarget> layers = null;

		/// <summary>
		/// other contextual scenes needed for this profil
		/// that will be unloaded with profil
		/// </summary>
		public List<string> deps = null;

		/// <summary>
		/// scenes that won't be unload on profil unload
		/// </summary>
		public List<string> statics = null;

		/// <summary>
		/// specific scene that are helper and not used in final app
		/// </summary>
		public List<string> helpers = null;

		/// <summary>
		/// keep handle of all loaded layers
		/// </summary>
		List<SceneTargetLoader> _assocs_buff = new();

		/// <summary>
		/// OPTIN
		/// separate layer scenes by order magnitude
		/// </summary>
		Dictionary<int, string[]> _ordered_scenes = null;

		/// <summary>
		/// has found anything
		/// </summary>
		public bool HasLayers
		{
			get
			{
				if (layers == null) return false;
				return layers.Count > 0;
			}
		}

		public bool IsValid
		{
			get
			{
				if (string.IsNullOrEmpty(_profilPath)) return false;
				if (layers.Count <= 0) return false;
				return true;
			}
		}

		public bool match(string context) => Context == context;
		public bool match(SceneProfil sp) => sp.Context == Context;

		public bool matchPath(string path)
		{
			return SceneTools.removePathBeforeFile(path).StartsWith(Context);
		}

		/// <summary>
		/// any of the layer within has filter contains
		/// </summary>
		public bool matchFilter(string filter)
		{
			if (string.IsNullOrEmpty(filter)) return true;
			if (!HasLayers) return false;

			// context must contains the filter
			if (!Context.Contains(filter))
			{
				return false;
			}

			// then we check layers
			foreach (var l in layers)
			{
				if (l.Contains(filter))
				{
					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// create a virtual delay after loadings layers & deps
		/// </summary>
		virtual protected float ed_getDebugLoadDelay() => 0f;

		readonly public GUIContent label;

		/// <summary>
		/// categoryUid is uniq PATH to scenes
		/// OR simply name of a context
		/// 
		/// ingame, want to load a scene
		/// force add to build settings is not available in builds
		/// </summary>
		public SceneProfil(string profilPath)
		{
			// from unity's resources ??
			if (profilPath.Contains("SceneManagement"))
			{
				Debug.LogError("invalid uid : " + profilPath);
				return;
			}

			// only keep context, remove path
			// path must be deduce by context
			string raw = SceneTools.removePathBeforeFile(profilPath);
			var split = raw.Split("_");

			if (split.Length <= 1)
			{
				Group = null;
				Scenette = null;
				Context = raw;
			}
			else
			{
				Group = split[0];
				Scenette = split[1];
				Context = Group + "_" + Scenette;
			}

			if (verbose) Debug.Log("+ SceneProfil <b>" + Context + "</b>");

			label = new GUIContent(Context);
			if (string.IsNullOrEmpty(Context))
			{
				Debug.LogError("/! profil : input = " + profilPath + " not compat");
				return;
			}

			// base layer search
			solveLayers(Context, getPaths());

			// nothing here
			// but context might want to add stuff
			solveContextuals();

			if (!IsValid)
			{
				Debug.LogWarning("profil path must not be null : " + Context);
				Debug.LogWarning("maybe context is not added to build settings");
			}
		}

		/// <summary>
		/// (re)solve deps[], statics[] & helpers[]
		/// overrides may depend on external state (prefs, toggles)
		/// so this must be called again before each load
		/// </summary>
		public void solveContextuals()
		{
			solveDeps();
			solveStatics();
			solveHelperLayers(); // after layers : helpers are picked FROM layers
		}

		/// <summary>
		/// all path to base scene of this profil
		/// </summary>
		virtual protected string[] getPaths()
		{
			// this might return null
			// @runtime : if scenes are not present in build settings
			// must give root name of category (no layer)
			var paths = filterAllPaths(true);

			if (paths == null) return null;

			// remove non-compat
			paths = filterPaths(paths);

			return paths.ToArray();
		}

		/// <summary>
		/// solve all base scenes of this profil
		/// </summary>
		virtual protected void solveLayers(string categoryUid, string[] paths)
		{
			if (layers == null) layers = new();

			if (paths == null) return;

			// solve layers & deps paths
			// adds deps

			layers.Clear();

			string[] layers_to_ignore = getFiltersOuts();

			foreach (var p in paths)
			{
				if (layers_to_ignore != null)
				{
					// must be ignored ?
					bool found = false;
					foreach (var f in layers_to_ignore)
					{
						if (p.Contains(f)) found = true;
					}

					if (found) continue;
				}

				SceneProfilTarget spt = new SceneProfilTarget(p);
				layers.Add(spt);
			}

			if (verbose) log(categoryUid + " : layers x " + layers.Count + " (parsed path x " + paths.Length + ")");
		}

		/// <summary>
		/// [optin] default is OFF (null)
		/// list of pattern[] to exclude scenes from layers
		/// </summary>
		virtual protected string[] getFiltersOuts() => null;

		/// <summary>
		/// ISSUE
		/// list of scene name that should be removed from layers
		/// </summary>
		public string[] getFilteredLayers()
		{
			var fs = getFiltersOuts();
			if (fs == null) return null;

			List<string> ret = new();
			foreach (var lyr in layers)
			{
				bool found = false;
				foreach (var f in fs)
				{
					if (lyr.Name.Contains(f)) found = true;
				}

				if (found) ret.Add(lyr.Name);
			}
			return ret.ToArray();
		}

		/// <summary>
		/// each profil with suffixes will be assigned matching order
		/// output layers MUST have continuous ordering and start at 0
		/// </summary>
		public SceneProfil sortByPattern(string[] suffixes, int[] orders)
		{
			if (suffixes == null) return this;

			Debug.Assert(suffixes.Length == orders.Length);

			log(Context + " | order by pattern x" + suffixes.Length);

			List<SceneProfilTarget> output = new();

			int group = -1;
			int _last_weight = int.MinValue;

			for (int i = 0; i < suffixes.Length; i++)
			{
				string suff = suffixes[i];
				int weight = orders[i];

				// collect matches for this suffix first
				List<SceneProfilTarget> matched = new();
				for (int j = 0; j < layers.Count; j++)
				{
					var lyr = layers[j];
					if (!lyr.IsPriority(suff)) continue;

					matched.Add(lyr);
					layers.RemoveAt(j);
					j--;
				}

				// no layers for this suffix -> don't consume a group slot
				if (matched.Count == 0) continue;

				// new group only when weight actually changes
				if (weight != _last_weight)
				{
					group++;
					_last_weight = weight;
				}

				foreach (var lyr in matched)
				{
					lyr.setOrder(group);
					output.Add(lyr);
				}
			}

			// +re-inject ignored by pattern
			foreach (var l in layers)
			{
				output.Add(l);
			}

			layers = output;

			return this;
		}

		public void refresh()
		{
			if (Application.isPlaying)
				return;

			if (_assocs_buff == null)
				_dirty = true;

			if (_dirty)
			{
				fetchAssocs(true);
			}

			_dirty = false;
		}

		public void setDirty()
		{
			_dirty = true;
		}

		void solveProfilPath(string refPath)
		{
			Debug.Assert(!string.IsNullOrEmpty(refPath), "no ref path given ?");
			Debug.Assert(refPath.IndexOf("/") > 0, "path has no '/' ?");

			// store path to scene (for ping)
			_profilDefaultScenePath = refPath;

			// keep any of the path as reference
			// to gatekeep others
			// remove scene name, keep only path
			_profilPath = refPath.Substring(0, refPath.LastIndexOf("/"));

			if (verbose) log(" + path     <b>" + _profilPath + "</b>");
		}

		/// <summary>
		/// extract all suited scenes from assetdatabase
		/// </summary>
		List<string> filterAllPaths(bool removeExt = false)
		{
			// gets ALL paths containing this cUID
			// checks if context is contained in scenes path
			var paths = getPaths(Context, removeExt);
			if (paths.Count <= 0)
			{
				Debug.LogWarning($"given base context : <b>{Context}</b> => empty paths[] (length = 0)");
				Debug.LogWarning("target context was <color=red>not added to build settings</color> ?");
				return null;
			}

			solveProfilPath(paths[0]);

			// filter paths
			if (verbose) log("filter paths (context:" + Context + ") from x" + paths.Count);

			for (int i = 0; i < paths.Count; i++)
			{
				// same path = keep
				bool toRemove = !checkSamePath(paths[i]);

				if (!toRemove)
				{
					if (verbose) Debug.Log("#" + i + " : " + paths[i]);
				}
				else
				{
					//Debug.Log("ignored: " + paths[i]);
					paths.RemoveAt(i);
					i--;
				}
			}

			return paths;
		}

		/// <summary>
		/// returns path to profil
		/// </summary>
		List<string> filterPaths(List<string> paths)
		{
			//if (verbose) Debug.Log("profil: setup(" + context + ") paths x" + paths.Count);

			Debug.Assert(paths.Count > 0, "paths empty ?");

			// clean paths
			for (int i = 0; i < paths.Count; i++)
			{
				paths[i] = SceneTools.removePathBeforeFile(paths[i]);
			}

			return paths;
		}

		/// <summary>
		/// force add = force adding all target scene into build settings
		/// </summary>
		virtual protected List<string> getPaths(string uid, bool removeExt = false)
		{
			var paths = SceneTools.getScenesPathsOfCategory(uid, removeExt);
			//var paths = SceneTools.getScenesPathsOfCategory(uid);
			return paths;
		}

		/// <summary>
		/// ce path est compat avec ce profil ?
		/// return : true if same path
		/// </summary>
		bool checkSamePath(string path)
		{
			// both this profil AND given path must share same path
			string copy = path.Substring(0, path.LastIndexOf("/"));

			return copy == _profilPath;
		}

		/// <summary>
		/// trying to extract uid 
		/// base_sub{_layer} => base_sub
		/// </summary>
		static public string extractContextFromPath(string path)
		{
			string ret = SceneTools.removePathBeforeFile(path);
			string[] split = ret.Split('_');

			// scene-name
			if (split.Length <= 0) return ret;

			// base_sub_layer
			if (split.Length == 2)
			{
				//base_sub
				ret = ret.Substring(0, ret.LastIndexOf("_"));
			}

			return ret;
		}

		/// <summary>
		/// pile de toutes les sc�nes qui seront a charger au runtime
		/// </summary>
		virtual public void solveDeps()
		{
			if (deps == null) deps = new();
			deps.Clear();
		}

		virtual public void solveStatics()
		{
			if (statics == null) statics = new();
			statics.Clear();
		}

		/// <summary>
		/// all scenes FROM LAYERS that are level design helpers
		/// </summary>
		virtual public void solveHelperLayers()
		{
			if (helpers == null) helpers = new();
			helpers.Clear();
		}

		public bool isSpecificLayersLoaded(string filter)
		{
			if (layers.Count <= 0) return true;

			foreach (var l in layers)
			{
				if (l.Name.Contains(filter))
				{
					if (!l.IsLoaded) return false;
				}
			}

			return true;
		}

		/// <summary>
		/// all layers[] loaded
		/// </summary>
		public bool isAllLayersLoaded()
		{
			if (layers.Count > 0)
			{
				foreach (var l in layers)
				{
					if (!l.IsLoaded) return false;
				}
			}
			return true;
		}

		/// <summary>
		/// load scenes using SceneManagement
		/// </summary>
		public void runtimeLoadProfil(Action<SceneProfil> onLoadedCompleted)
		{
			if (!IsValid)
			{
				Debug.LogWarning("INVALID : can't load : " + Context);
				onLoadedCompleted?.Invoke(this);
				return;
			}

			log("> load.statics x" + statics.Count);
			loadStatics(() =>
			{
				log("> load.deps x" + statics.Count);
				loadDeps(() =>
				{
					log("> load.layers x" + layers.Count);
					loadLayers(() =>
					{
						onLoadedCompleted?.Invoke(this);
					});
				});
			});
		}

		/// <summary>
		/// global scenes (across project)
		/// </summary>
		virtual protected void loadStatics(Action onCompletion)
		{
			loadScenes(statics.ToArray(), (scs) =>
			{
				onCompletion?.Invoke();
			});
		}

		/// <summary>
		/// specific profil dependencies
		/// </summary>
		virtual protected void loadDeps(Action onCompletion)
		{
			loadScenes(deps.ToArray(), (scs) =>
			{
				onCompletion?.Invoke();
			});
		}

		/// <summary>
		/// 
		/// </summary>
		virtual protected void loadLayers(Action onCompletion)
		{
			_assocs_buff.Clear();

			// optin
			if (_ordered_scenes != null)
			{
				// load by group layered
				loadLayerNested(0, onCompletion);
			}
			else
			{
				// normal load of all layers, unsorted
				loadScenes(getLayersScenesNames(),
					(scs) =>
					{
						// record loaded scenes
						keepLoadedTargets(scs);

						onCompletion?.Invoke();
					});
			}

		}

		virtual protected SceneLoaderRunner.RunnerSettings GetLoadSettings() => null;

		/// <summary>
		/// use order separation to delay load per group
		/// </summary>
		void loadLayerNested(int index, Action cmpl)
		{
			if (_ordered_scenes == null) return;

			log("order load layers");

			// arrived at last group
			if (index >= _ordered_scenes.Count)
			{
				cmpl?.Invoke();
				return;
			}

			// issue detection
			if (!_ordered_scenes.ContainsKey(index))
			{
				Debug.LogError($"index:{index} not contained in ordered dico ↓↓↓");
				foreach (var kp in _ordered_scenes)
				{
					Debug.Log("> " + kp.Key);
					foreach (var s in kp.Value) Debug.Log(">> " + s);
				}

				cmpl?.Invoke();
				return;
			}

			var _sett = GetLoadSettings();

			var runner = SceneLoader.loadScenes(_ordered_scenes[index]);
			runner.settings = _sett ?? runner.settings;
			runner.onCompletion = (scs) =>
			{
				//record loaded scene
				keepLoadedTargets(scs);

				// load next group
				loadLayerNested(index + 1, cmpl);
			};
		}

		/// <summary>
		/// wrapper to add
		/// - debug listing
		/// - editor delay
		/// </summary>
		void loadScenes(string[] scenes, Action<SceneTargetLoader[]> onCompletion)
		{
			if (scenes.Length <= 0)
			{
				//Debug.LogWarning(getStamp() + " deps array is empty ?");
				onCompletion.Invoke(new SceneTargetLoader[0]);
				return;
			}

			if (verbose)
			{
				log("load.scenes x" + scenes.Length);
				for (int i = 0; i < scenes.Length; i++) Debug.Log(" > scene:" + scenes[i]);
			}

			float delay = 0f;

#if UNITY_EDITOR
			delay = ed_getDebugLoadDelay();
#endif

			var r = SceneLoader.loadScenes(scenes);
			r.onCompletion = onCompletion;
		}

		void keepLoadedTargets(SceneTargetLoader[] scs)
		{
			foreach (var s in scs)
			{
				if (_assocs_buff.Contains(s)) continue;
				_assocs_buff.Add(s);
			}
		}

		/// <summary>
		/// return a list of layers[] scenes filtered by selector pattern
		/// </summary>
		public SceneProfilTarget[] SelectLayersTargets(string selector)
		{
			List<SceneProfilTarget> ret = new();
			for (int i = 0; i < layers.Count; i++)
			{
				if (!layers[i].Name.Contains(selector)) continue;
				ret.Add(layers[i]);
			}
			return ret.ToArray();
		}

		/// <summary>
		/// return a list of layers[] names filtered by selector pattern
		/// </summary>
		public string[] SelectLayersNames(string selector)
		{
			List<string> ret = new();
			for (int i = 0; i < layers.Count; i++)
			{
				if (!layers[i].Name.Contains(selector)) continue;
				ret.Add(layers[i].Name);
			}
			return ret.ToArray();
		}

		/// <summary>
		/// just load specific scenes
		/// </summary>
		public void runtimeLoadSpecifics(string[] targets, Action onCompleted = null)
			=> loadScenes(targets, (scs) =>
			{
				onCompleted?.Invoke();
			});

		public void runtimeUnloadSpecifics(string[] targets, Action onCompleted = null)
		{
			SceneUnloader.unloadScenes(targets, onCompleted);
		}

		/// <summary>
		/// separate scenes names to load by order magnitude
		/// </summary>
		public SceneProfil optinLayersOrdered()
		{
			var ret = new Dictionary<int, List<string>>();

			foreach (var l in layers)
			{
				if (!ret.ContainsKey(l.Order)) ret.Add(l.Order, new());
				ret[l.Order].Add(l.Name);
			}

			_ordered_scenes = ret
				.OrderBy(kp => kp.Key)
				.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());

			if (verbose)
			{
				foreach (var kp in _ordered_scenes)
				{
					Debug.Log($"[{kp.Key} => {kp.Value.Length}]");
					foreach (var l in kp.Value)
					{
						Debug.Log($" > {l}");
					}
				}
			}

			return this;
		}

		/// <summary>
		/// transform layers[] to string[] of Names
		/// </summary>
		protected string[] getLayersScenesNames()
		{
			string[] ret = new string[layers.Count];
			for (int i = 0; i < layers.Count; i++)
			{
				ret[i] = layers[i].Name; // scene name
			}
			return ret;
		}

		public void runtimeUnloadProfil(Action onUnloadCompleted)
		{
			if (!Application.isPlaying) return;

			if (verbose) log("build unload : <b>" + label + "</b>");

			if (layers == null)
			{
				if (verbose) log("null layers");

				onUnloadCompleted?.Invoke();
				return;
			}

			if (layers.Count <= 0)
			{
				if (verbose)
					log("empty layers");

				onUnloadCompleted?.Invoke();
				return;
			}

			SceneUnloader.unloadScenes(getLayersScenesNames(), onUnloadCompleted);
		}

		List<SceneTargetLoader> fetchAssocs(bool force)
		{
			if (_assocs_buff.Count <= 0 || force)
			{
				_assocs_buff.Clear();
				_assocs_buff.AddRange(SceneTargetLoader.solveScenesAssocs(getLayersScenesNames()));
				_assocs_buff.AddRange(SceneTargetLoader.solveScenesAssocs(deps.ToArray()));
			}

			return _assocs_buff;
		}

#if UNITY_EDITOR

		void forceAddToBuildSettings()
		{
			List<EditorBuildSettingsScene> tmp = new();

			// keep existing
			if (EditorBuildSettings.scenes != null)
			{
				if (EditorBuildSettings.scenes.Length > 0)
					tmp.AddRange(EditorBuildSettings.scenes);
			}

			var scenes = filterAllPaths(false); // gather linked scenes

			if (scenes.Count <= 0)
			{
				if (verbose)
					Debug.LogWarning("no scenes returned after filtering ?");

				return;
			}

			foreach (string path in scenes)
			{
				// no duplicates
				if (tmp.Exists(x => x.path == path))
				{
					if (verbose)
						Debug.LogWarning("duplicate, skipping");

					continue;
				}

				// /! path NEEDS extension
				tmp.Add(new EditorBuildSettingsScene(path, true));
			}

			if (tmp.Count <= 0)
			{
				if (verbose)
					Debug.LogWarning("nothing to add to build settings ?");

				return;
			}

			//assign
			EditorBuildSettings.scenes = tmp.ToArray();

			if (verbose)
			{
				log("was (re)added to build settings x" + tmp.Count);

				for (int i = 0; i < EditorBuildSettings.scenes.Length; i++)
				{
					log("#" + i + " => " + EditorBuildSettings.scenes[i].path);
				}

				log("total build settings scenes x" + EditorBuildSettings.scenes.Length);
			}

		}

		/// <summary>
		/// replace context = remove all other scenes
		/// </summary>
		public void editorLoadProfil(bool replaceContext, bool forceAddBuildSettings = false)
		{
			if (Application.isPlaying)
			{
				Debug.LogWarning("maybe not at runtime ? let me know why");
				return;
			}

			// first check that scenes are added to build settings ?
			if (forceAddBuildSettings) forceAddToBuildSettings();

			// lists are cached since ctor : external state (toggles, prefs) may have changed
			editorResolveContextuals();

			log($"editorLoad <b>{label}</b>");
			if (verbose) Debug.Log(stringify());

			// first : load base scene NON ADDITIVE to replace full context
			// additive check : might wanna replace context
			if (layers.Count > 0)
			{
				UnityEditor.SceneManagement.OpenSceneMode mode = UnityEditor.SceneManagement.OpenSceneMode.Single;
				if (!replaceContext) mode = UnityEditor.SceneManagement.OpenSceneMode.Additive;

				string baseScene = layers[0].Name;
				if (verbose) log($"loading base scene {baseScene}");
				SceneLoaderEditor.loadScene(baseScene, mode);
			}

			List<string> toLoads = new();

			foreach (var l in layers) toLoads.Add(l.Name);
			toLoads.AddRange(deps);
			toLoads.AddRange(statics);
			toLoads.AddRange(helpers);

			// load all
			// layers[0] is empty ?
			for (int i = 0; i < toLoads.Count; i++)
			{
				if (verbose) log($"loading layer:{toLoads[i]}");
				SceneLoaderEditor.loadScene(toLoads[i]); // additive
			}
		}

		/// <summary>
		/// re-solve deps/statics/helpers
		/// and close scenes that are no longer part of any of these lists
		/// (ie : a static that was toggled off)
		/// </summary>
		void editorResolveContextuals()
		{
			HashSet<string> before = new();
			before.UnionWith(deps);
			before.UnionWith(statics);
			before.UnionWith(helpers);

			solveContextuals();

			before.ExceptWith(deps);
			before.ExceptWith(statics);
			before.ExceptWith(helpers);

			foreach (var l in layers) before.Remove(l.Name); // never close a layer here

			foreach (var nm in before)
			{
				if (verbose) log($"no longer contextual, closing : {nm}");
				SceneLoaderEditor.unloadScene(nm);
			}
		}

		public void editorUnloadProfil()
		{
			//solveDeps();

			if (verbose) log($"editorUnload()");

			foreach (var l in layers) l.editorUnload();
			foreach (var d in deps) SceneLoaderEditor.unloadScene(d);
			foreach (var ed in helpers) SceneLoaderEditor.unloadScene(ed);

			// NOT STATICS : statics are meant to stay loaded

			//var sc = UnityEditor.SceneManagement.EditorSceneManager.GetSceneByName(layers[0]);
			//UnityEditor.SceneManagement.EditorSceneManager.CloseScene(sc, true);
		}
#endif

		public GameObject extractRoot(string sceneName, string rootName)
		{
			Scene? sc = extractScene(sceneName);

			if (sc == null)
				return null;

			foreach (var root in sc.Value.GetRootGameObjects())
			{
				if (root.name.Contains(rootName))
					return root;
			}

			return null;
		}

		public Scene? extractScene(string nm)
		{
			refresh();

			if (_assocs_buff == null)
				return null;

			if (_assocs_buff.Count <= 0)
			{
				return null;
			}

			foreach (var assoc in _assocs_buff)
			{
				if (assoc.handle.name.Contains(nm))
				{
					return assoc.handle;
				}
			}

			return null;
		}

		public Scene? extractMainScene()
		{
			refresh();

			if (_assocs_buff == null)
				return null;

			if (_assocs_buff.Count <= 0)
			{
				return null;
			}

			if (_assocs_buff[0].isLoaded())
			{
				return _assocs_buff[0].handle;
			}

			return null;
		}

		virtual public string stringify()
		{
			string output = getStamp();
			if (!string.IsNullOrEmpty(_profilPath)) output += " path:" + _profilPath;

			if (layers != null && layers.Count > 0)
			{
				output += " layers[" + layers.Count + "]";
			}
			if (deps != null && deps.Count > 0) output += " deps[" + deps.Count + "]";
			if (statics != null && statics.Count > 0) output += " statics[" + statics.Count + "]";

			if (layers != null)
			{
				foreach (var l in layers)
				{
					output += "\n  lyr#" + l.Name + "?" + l.IsLoaded;
				}
			}

			if (helpers != null)
			{
				foreach (var ld in helpers)
				{
					output += "\n  ld#" + ld;
				}
			}

			return output;
		}

		[System.Diagnostics.Conditional("UNITY_EDITOR")]
		protected void log(string msg)
		{
			if (!verbose) return;
			Debug.Log("{" + Context + "} > " + msg);
		}

		string getStamp() => "{" + GetType() + ":" + Context + "} ";

		static public string FilterContext(string context)
		{
			var split = context.Split("_");
			if (split.Length <= 1) return context;
			return split[0] + "_" + split[1];
		}


	}


}
