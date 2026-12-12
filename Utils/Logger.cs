using ULogger = UnityEngine.Debug;
using Object = UnityEngine.Object;
using System.IO;
using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using ILogger = UnityEngine.ILogger;
using System.Text;
using System.Diagnostics;




#if UNITY_EDITOR
using UnityEditor;
using UProgress = UnityEditor.Progress;
#endif // UNITY_EDITOR

namespace Nox.CCK.Utils {
	public class Logger : ILogger {
		public static readonly List<LogEntry> History = new();

		public const int MaxLogLines = 1000;

		/// <summary>
		/// How many entries are dropped at once once the history is full. Trimming one entry per log
		/// shifted the whole list every time (a capture showed <c>Buffer.Memmove</c> 855 times over
		/// 200 frames originating here); dropping a block amortizes that to one shift per batch.
		/// </summary>
		private const int HistoryTrimBatch = MaxLogLines / 8;
		public const long MaxLogSize = 1024 * 1024 * 10; // 10 MB

		// Cached: these never change at runtime and Path.Combine + the old AppPath getter
		// (filesystem lookup) were executed on every single log call.
		private static string _logDir;
		private static string _logFile;

		public static string LogDir
			=> _logDir ??= Path.Combine(Constants.AppPath, "logs");

		public static string LogFile
			=> _logFile ??= Path.Combine(LogDir, "latest.log");

		public static byte LogID { get; private set; } = 0;
		public static bool IsInitialized { get; private set; } = false;

		private static readonly object FileLock = new();
		// Persistent writer – kept open to avoid OS file-handle open/close overhead (~1-2ms each).
		private static StreamWriter _logWriter;
		// Characters written to the current log file, used to rotate on size without a
		// File.Exists + FileInfo stat on every log line. Guarded by FileLock.
		private static long _logBytes;

		// Lines waiting to be written. A capture showed the line-at-a-time write (with AutoFlush)
		// costing a syscall per log line on the frame loop, so writes are batched into one flush.
		private static readonly List<string> PendingLines = new();
		private static readonly object PendingLock = new();
		private static bool _flushScheduled;

		// > 0 while this class emits to the Unity console: the console callback must not mirror them back.
		private static int _echoing;
		private static bool _capturingUnityLogs;
		private static bool _unityLogsHooked;


		public ILogHandler logHandler { get; set; } = ULogger.unityLogger.logHandler;
		public bool logEnabled { get; set; } = true;
		public UnityEngine.LogType filterLogType { get; set; } = UnityEngine.LogType.Log;

		private Logger() {
			// Constructor privé pour le singleton
		}

		/// <summary>
		/// Logs get no Unity stack trace: its first frames are always Debug.Log and this class, and stripping
		/// them needs the console "Strip logging callstack" preference. The message carries
		/// <see cref="FormatTrace"/> instead, with each location wrapped in the markup the console turns into
		/// a link that opens the file at that line. Warnings, errors, asserts and exceptions keep Unity's own
		/// trace: they are rare and it is the one the console can jump from.
		/// </summary>
		private static void ApplyConsoleStackTraceSettings() {
			try {
				Application.SetStackTraceLogType(UnityEngine.LogType.Log, StackTraceLogType.None);
			} catch (Exception e) {
				ULogger.LogWarning($"[Logger] Could not change the console stack trace setting: {e.Message}");
			}
		}

		/// <summary>Levels whose console line carries the filtered trace (<c>Editor</c> only exists in the editor).</summary>
		private static bool IsTraceLevel(LogType type)
#if UNITY_EDITOR
			=> type is LogType.Log or LogType.Debug or LogType.Editor;
#else
			=> type is LogType.Log or LogType.Debug;
#endif

#if UNITY_EDITOR
		[InitializeOnLoadMethod]
		private static void EditorInit() {
			Init();
			IsInitialized = true;
			ApplyConsoleStackTraceSettings();
			HookUnityLogs();
		}


		[MenuItem("Nox/Logger/Open Latest Log")]
		private static void OpenLatestLog() {
			if (File.Exists(LogFile))
				EditorUtility.OpenWithDefaultApp(LogFile);
			else
				OpenDialog("Nox Logger", "No log file found.", "OK");
		}

		[MenuItem("Nox/Logger/Reveal Latest Log")]
		private static void RevealLatestLog() {
			if (File.Exists(LogFile))
				EditorUtility.RevealInFinder(LogFile);
			else
				OpenDialog("Nox Logger", "No log file found.", "OK");
		}

		[MenuItem("Nox/Logger/Clear Logs")]
		private static void ClearLog() {
			var files = Directory.GetFiles(LogDir);
			foreach (var file in files)
				File.Delete(file);
			Init();
		}

		[MenuItem("Nox/Logger/Open Editor Log")]
		private static void OpenUnityLog() {
			var logPath = Application.consoleLogPath;
			if (File.Exists(logPath))
				EditorUtility.OpenWithDefaultApp(logPath);
			else
				OpenDialog("Nox Logger", "No Unity log file found.", "OK");
		}

		[MenuItem("Nox/Logger/Open Runtime Log")]
		private static void OpenRuntimeLog() {
			var logPath = Application.persistentDataPath + "/Player.log";
			if (File.Exists(logPath))
				EditorUtility.OpenWithDefaultApp(logPath);
			else
				OpenDialog("Nox Logger", "No runtime log file found.", "OK");
		}

		/// <summary>
		/// Opens a dialog in the Editor with a title, message, and buttons.
		/// If cancel is null, it will only have an OK button.
		/// </summary>
		/// <param name="title"></param>
		/// <param name="message"></param>
		/// <param name="ok"></param>
		/// <param name="cancel"></param>
		/// <returns></returns>
		public static bool OpenDialog(string title, string message, string ok, string cancel = null)
			=> string.IsNullOrEmpty(cancel)
				? EditorUtility.DisplayDialog(title, message, ok)
				: EditorUtility.DisplayDialog(title, message, ok, cancel);

		/// <summary>
		/// Displays a progress bar in the Editor.
		/// </summary>
		/// <param name="title"></param>
		/// <param name="message"></param>
		/// <param name="progress"></param>
		/// <param name="background">If true, uses Unity's Background Tasks Progress API instead of a modal dialog.</param>
		public static void ShowProgress(string title, string message, float progress, bool background = false) {
			if (background) {
				var id = ProgressId;
				if (id == -1 || !UProgress.Exists(id))
					ProgressId = id = UProgress.Start(title, message, UProgress.Options.Managed);

				UProgress.Report(id, progress < 0f ? -1f : progress, message);
			} else {
				EditorUtility.DisplayProgressBar(title, message, progress);
			}

			OnProgress.Invoke(true, title, message, progress);
		}

		/// <summary>
		/// Clears the progress bar in the Editor.
		/// </summary>
		public static void ClearProgress() {
			var id = ProgressId;
			if (id != -1) {
				if (UProgress.Exists(id))
					UProgress.Remove(id);
				ProgressId = -1;
			}

			EditorUtility.ClearProgressBar();
			OnProgress.Invoke(false, null, null, -1f);
		}

		/// <summary>
		/// Key of the Background Tasks entry id in <see cref="SessionState"/>.
		/// </summary>
		private const string ProgressIdKey = "nox.logger.progress_id";

		/// <summary>
		/// Id of the Background Tasks entry.
		/// <para>
		/// The entry belongs to the Editor and outlives the scripting domain, while a static field does
		/// not: after a reload the id was lost and the entry could never be removed, so every reload left
		/// one more "loading" task running in the Background Tasks window. <see cref="SessionState"/>
		/// survives the reload, so the next domain knows which entry to clean up.
		/// </para>
		/// </summary>
		private static int ProgressId {
			get => SessionState.GetInt(ProgressIdKey, -1);
			set => SessionState.SetInt(ProgressIdKey, value);
		}

		/// <summary>
		/// Removes the Background Tasks entry a previous domain did not finish (it was interrupted by a
		/// reload while loading/showing progress), then forgets it.
		/// </summary>
		[InitializeOnLoadMethod]
		private static void CleanupStaleProgress() {
			var id = ProgressId;
			if (id == -1)
				return;

			if (UProgress.Exists(id)) {
				UProgress.Remove(id);
				ULogger.Log($"[{nameof(Logger)}] Removed the background task left by the previous domain (#{id}).");
			}

			ProgressId = -1;
		}

#else
		public static void ShowProgress(string title, string message, float progress, bool background = false)
			=> OnProgress.Invoke(true, title, message, progress);

		public static void ClearProgress()
			=> OnProgress.Invoke(false, null, null, -1f);

#endif

		public static readonly UnityEvent<bool, string, string, float> OnProgress = new();
		public static readonly UnityEvent<LogType, string, string, Object> OnLog = new();

		public static void Init() {
			lock (FileLock) {
				_logWriter?.Close();
				_logWriter = null;

				if (!Directory.Exists(LogDir))
					Directory.CreateDirectory(LogDir);

				if (File.Exists(LogFile)) {
					var existing = new FileInfo(LogFile);
					if (existing.Length > 0) {
						var creationTime = existing.CreationTime;
						var prefix = $"log_{creationTime:yyyy-MM-dd_HH-mm-ss}_";
						string newFileName;
						var next = 0;
						foreach (var archived in Directory.GetFiles(LogDir, prefix + "*.log")) {
							var suffix = Path.GetFileNameWithoutExtension(archived)[prefix.Length..];
							if (int.TryParse(suffix, out var index) && index >= next)
								next = index + 1;
						}

						do {
							newFileName = Path.Combine(LogDir, $"{prefix}{next++}.log");
						} while (File.Exists(newFileName));

						try {
							File.Move(LogFile, newFileName);
						} catch (IOException) {
							// The file is held open by another process (e.g. a second game instance or the editor).
							// Skip rotation and fall through to truncate+overwrite with FileMode.Create below.
						}
					}
				}

				_logWriter = new StreamWriter(
					new FileStream(LogFile, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)
				) { AutoFlush = false };

				LogID = (byte)new System.Random().Next(byte.MinValue, byte.MaxValue);
				var header = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {LogID:X2}] Logger initialized.";
				_logWriter.WriteLine(header);
				_logBytes = header.Length + Environment.NewLine.Length;
			}
		}

		// == Log methods with various overloads for convenience ==

		[HideInCallstack]
		public static void Log(object message, string tag = null)
			=> Print(LogType.Log, message, tag: tag);

		[HideInCallstack]
		public static void LogWarning(object message, string tag = null)
			=> Print(LogType.Warning, message, tag: tag);

		[HideInCallstack]
		public static void LogError(object message, string tag = null)
			=> Print(LogType.Error, message, tag: tag);

		[HideInCallstack]
		public static void LogException(Exception exception, string tag = null)
			=> Print(LogType.Exception, exception, tag: tag);

		[HideInCallstack]
		public static void LogDebug(object message, string tag = null)
			=> Print(LogType.Debug, message, tag: tag);


		// == Log methods with context ==

		[HideInCallstack]
		public static void Log(object message, Object context, string tag = null)
			=> Print(LogType.Log, message, context, tag: tag);

		[HideInCallstack]
		public static void LogWarning(object message, Object context, string tag = null)
			=> Print(LogType.Warning, message, context, tag: tag);

		[HideInCallstack]
		public static void LogError(object message, Object context, string tag = null)
			=> Print(LogType.Exception, message, context, tag: tag);

		[HideInCallstack]
		public static void LogException(Exception exception, Object context, string tag = null)
			=> Print(LogType.Exception, exception, context, tag);

		[HideInCallstack]
		public static void LogDebug(object message, Object context, string tag = null)
			=> Print(LogType.Debug, message, context, tag: tag);

		// ILogger interface methods
		[HideInCallstack]
		public void LogFormat(UnityEngine.LogType logType, string format, params object[] args) {
			if (!logEnabled)
				return;
			var message = string.Format(format, args);
			Print(ConvertLogType(logType), message);
		}

		[HideInCallstack]
		public void LogFormat(UnityEngine.LogType logType, Object context, string format, params object[] args) {
			if (!logEnabled)
				return;
			var message = string.Format(format, args);
			Print(ConvertLogType(logType), message, context);
		}

		public bool IsLogTypeAllowed(UnityEngine.LogType logType) {
			if (!logEnabled)
				return false;
			return (int)filterLogType >= (int)logType;
		}

		[HideInCallstack]
		public void Log(UnityEngine.LogType logType, object message) {
			if (!logEnabled)
				return;
			Print(ConvertLogType(logType), message);
		}

		[HideInCallstack]
		public void Log(UnityEngine.LogType logType, object message, Object context) {
			if (!logEnabled)
				return;
			Print(ConvertLogType(logType), message, context);
		}

		[HideInCallstack]
		public void Log(UnityEngine.LogType logType, string tag, object message) {
			if (!logEnabled)
				return;
			Print(ConvertLogType(logType), message, tag: tag);
		}

		[HideInCallstack]
		public void Log(UnityEngine.LogType logType, string tag, object message, Object context) {
			if (!logEnabled)
				return;
			Print(ConvertLogType(logType), message, context, tag: tag);
		}

		[HideInCallstack]
		public void Log(object message) {
			if (!logEnabled)
				return;
			Print(LogType.Log, message);
		}

		[HideInCallstack]
		public void Log(string tag, object message) {
			if (!logEnabled)
				return;
			Print(LogType.Log, message, tag: tag);
		}

		[HideInCallstack]
		public void Log(string tag, object message, Object context) {
			if (!logEnabled)
				return;
			Print(LogType.Log, message, context, tag: tag);
		}



		[HideInCallstack]
		public void LogWarning(string tag, object message) {
			if (!logEnabled)
				return;
			Print(LogType.Warning, message, tag: tag);
		}

		[HideInCallstack]
		public void LogWarning(string tag, object message, Object context) {
			if (!logEnabled)
				return;
			Print(LogType.Warning, message, context, tag: tag);
		}

		[HideInCallstack]
		public void LogError(string tag, object message) {
			if (!logEnabled)
				return;
			Print(LogType.Error, message, tag: tag);
		}

		[HideInCallstack]
		public void LogError(string tag, object message, Object context) {
			if (!logEnabled)
				return;
			Print(LogType.Error, message, context, tag: tag);
		}

		[HideInCallstack]
		public void LogException(Exception exception, Object context) {
			if (!logEnabled)
				return;
			Print(LogType.Exception, exception, context);
		}

		[HideInCallstack]
		public void LogException(Exception exception) {
			if (!logEnabled)
				return;
			Print(LogType.Exception, exception);
		}


		private static LogType ConvertLogType(UnityEngine.LogType type)
			=> type switch {
				UnityEngine.LogType.Log => LogType.Log,
				UnityEngine.LogType.Warning => LogType.Warning,
				UnityEngine.LogType.Assert => LogType.Assert,
				UnityEngine.LogType.Exception => LogType.Exception,
				UnityEngine.LogType.Error => LogType.Error,
				_ => LogType.Debug
			};


		public static readonly string[] IgnoreStack = {
			"AsyncUniTask",
			"AwaiterActions",
			"CompletionSource",
			"InvokableCall.Invoke",
			"AsyncUniTask`1.Run",
			"AsyncUniTask`2.Run",
			"AsyncUniTaskMethodBuilder.Start",
			"UnityEvent.Invoke",
			"UnityWebRequestAsyncOperationConfiguredSource.MoveNext",
			"UnityWebRequestAsyncOperationConfiguredSource.Continuation",
			"AsyncOperation.InvokeCompletionEvent",
			"AsyncOperation.InvokeCompletionEvent",
			"PlayerLoopRunner.RunCore",
			"ContinuationQueue.RunCore",
			"ContinuationQueue.Update",
			"ContinuationQueue.Run",
			"PlayerLoopHelper.ForceEditorPlayerLoopUpdate"
		};

		private static bool? _debugLoggingCache;
		private static bool? _debugStackTraceCache;

		public static bool DebugLogging {
			get {
				if (_debugLoggingCache.HasValue) return _debugLoggingCache.Value;
				_debugLoggingCache = Config.Load().Get("debug.logging", Application.isEditor);
				return _debugLoggingCache.Value;
			}
			set {
				_debugLoggingCache = value;
				var config = Config.Load();
				config.Set("debug.logging", value);
				config.Save();
			}
		}

		public static bool DebugStackTrace {
			get {
				if (_debugStackTraceCache.HasValue) return _debugStackTraceCache.Value;
				_debugStackTraceCache = Config.Load().Get("debug.stacktrace", false);
				return _debugStackTraceCache.Value;
			}
			set {
				_debugStackTraceCache = value;
				var config = Config.Load();
				config.Set("debug.stacktrace", value);
				config.Save();

#if UNITY_EDITOR
				// The menu toggle is the only writer: keep the console in step with the file trace.
				ApplyConsoleStackTraceSettings();
#endif
			}
		}

#if UNITY_EDITOR
		[MenuItem("Nox/Logger/Toggle Debug Logging")]
		private static void ToggleDebugLogging() {
			DebugLogging = !DebugLogging;
			ULogger.Log($"[Logger] debug.logging = {DebugLogging}");
		}

		[MenuItem("Nox/Logger/Toggle Debug Logging", true)]
		private static bool ToggleDebugLoggingValidate() {
			UnityEditor.Menu.SetChecked("Nox/Logger/Toggle Debug Logging", DebugLogging);
			return true;
		}

		[MenuItem("Nox/Logger/Toggle Stack Trace")]
		private static void ToggleDebugStackTrace() {
			DebugStackTrace = !DebugStackTrace;
			ULogger.Log($"[Logger] debug.stacktrace = {DebugStackTrace}");
		}

		[MenuItem("Nox/Logger/Toggle Stack Trace", true)]
		private static bool ToggleDebugStackTraceValidate() {
			UnityEditor.Menu.SetChecked("Nox/Logger/Toggle Stack Trace", DebugStackTrace);
			return true;
		}
#endif

		// ReSharper disable Unity.PerformanceAnalysis
		[HideInCallstack]
		public static void Print(
			LogType type,
			object message,
			Object context = null,
			string tag = null
		) => PrintCore(
			type,
			message,
			context,
			tag,
			echo: true,
			traceOverride: null
		);

		/// <summary>
		/// Whether the lines Unity itself writes to its console (compile errors, warnings of other
		/// packages, asserts, exceptions) are mirrored into the Nox log.
		/// </summary>
		public static bool CaptureUnityLogs { get; set; } = true;

		/// <param name="echo">
		/// Write the line to the Unity console too. Off when the line comes *from* that console, otherwise
		/// it would be echoed back forever.
		/// </param>
		/// <param name="traceOverride">Stack trace the caller already has (Unity hands one with its lines).</param>
		[HideInCallstack]
		private static void PrintCore(
			LogType type,
			object message,
			Object context,
			string tag,
			bool echo,
			string traceOverride
		) {
			// Suppressed debug lines bail out before anything else: they used to be converted to a
			// string and pushed to the OnLog listeners (control clients) even when debug logging is
			// off, which also made the live stream inconsistent with History (unsuppressed only).
			if (type == LogType.Debug && !DebugLogging)
				return;

			message ??= "<null>";
			var logMessage = message.ToString();
			OnLog.Invoke(type, tag, logMessage, context);

			try {
				System.Diagnostics.StackFrame[] frames = null;
				string stackTraceStr = null;

				if (traceOverride != null) {
					stackTraceStr = traceOverride;
				} else {
					var needsStackTrace = DebugStackTrace
						|| type is LogType.Error
							or LogType.Warning
							or LogType.Exception;
					if (needsStackTrace) {
						frames = CaptureFrames(DebugStackTrace);
						stackTraceStr = FormatTrace(frames);
					}
				}

				var timestamp = DateTime.Now;
				var className  = traceOverride != null ? "Unity" : "<UnknownClass>";
				var methodName = traceOverride != null ? "Console" : "<UnknownMethod>";

				if (frames is { Length: > 0 })
					foreach (var frame in frames) {
						var method = frame.GetMethod();
						var name = method?.Name;

						if (name == null || IsLoggingFrame(method.DeclaringType))
							continue;

						methodName = name;
						className = method.DeclaringType?.Name ?? className;

						if (!ShouldSkipFrame(className, methodName))
							break;
					}

				var line = $"[{timestamp:yyyy-MM-dd HH:mm:ss.fff} {LogID:X2}] [{type}] [{(string.IsNullOrEmpty(tag) ? "" : tag + ":")}{className}.{methodName}] {logMessage}";
				EnqueueWrite(line, stackTraceStr);

				if (History.Count >= MaxLogLines)
					History.RemoveRange(0, HistoryTrimBatch);

				var entry = new LogEntry {
					Type = type,
					Tag = tag,
					Message = logMessage,
					Context = context,
					Timestamp = timestamp
				};
				History.Add(entry);

				if (!echo)
					return;

				var trace = IsTraceLevel(type)
					? FormatTrace(frames, links: true)
					: null;
				var parsed = ConsoleMessage(ParseToString(entry), trace, type);

				_echoing++;

				try {
					switch (type) {
						case LogType.Log:
							ULogger.Log(parsed, context);
							break;
						case LogType.Warning:
							ULogger.LogWarning(parsed, context);
							break;
						case LogType.Error:
							ULogger.LogError(parsed, context);
							break;
						case LogType.Debug:
							ULogger.Log(parsed, context);
							break;
#if UNITY_EDITOR
						case LogType.Editor:
							ULogger.Log(parsed, context);
							break;
#endif
						case LogType.Assert:
							ULogger.LogAssertion(parsed, context);
							break;
						case LogType.Exception:
							ULogger.LogError(
								message is Exception o
									? new Exception(parsed, o)
									: new Exception(parsed),
								context);
							break;
						default:
							ULogger.Log(parsed, context);
							break;
					}
				} finally {
					_echoing--;
				}
			} catch (Exception e) {
				// Echoing a failure through the Unity console would be mirrored back by OnUnityLog.
				_capturingUnityLogs = true;

				try {
					ULogger.LogException(e);
				} finally {
					_capturingUnityLogs = false;
				}
			}
		}

		// == File writing ==

		/// <summary>
		/// Buffers a line (and its trace) and schedules a single flush: writing and flushing line by
		/// line cost one syscall per log entry, which a capture showed on the frame loop.
		/// </summary>
		private static void EnqueueWrite(string line, string trace) {
			lock (PendingLock) {
				PendingLines.Add(line);

				if (trace != null)
					PendingLines.Add(trace);
			}

			if (_flushScheduled)
				return;

			_flushScheduled = true;
			UniTask.Post(FlushWrites);
		}

		private static void FlushWrites() {
			_flushScheduled = false;

			string[] lines;

			lock (PendingLock) {
				if (PendingLines.Count == 0)
					return;

				lines = PendingLines.ToArray();
				PendingLines.Clear();
			}

			try {
				lock (FileLock) {
					if (!IsInitialized) {
						Init();
						IsInitialized = true;
					} else if (_logWriter == null || _logBytes > MaxLogSize) {
						Init();
						_logWriter.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {LogID:X2}] [Log] [Logger.OnLog] Log file exceeded maximum size and was rotated.");
					}

					foreach (var line in lines) {
						_logWriter.WriteLine(line);
						_logBytes += line.Length + Environment.NewLine.Length;
					}

					_logWriter.Flush();
				}
			} catch (Exception e) {
				_capturingUnityLogs = true;

				try {
					ULogger.LogException(e);
				} finally {
					_capturingUnityLogs = false;
				}
			}
		}

		// == Stack traces ==

		/// <summary>
		/// Console text of a line: Unity no longer builds a trace for logs, so the filtered one is appended
		/// (and only for the levels whose message carries it).
		/// </summary>
		private static string ConsoleMessage(string parsed, string trace, LogType type) {
			if (trace == null || !IsTraceLevel(type))
				return parsed;

			return new StringBuilder(parsed.Length + trace.Length + 1)
				.Append(parsed)
				.Append('\n')
				.Append(trace)
				.ToString();
		}

		/// <summary>Frames of the current call; <paramref name="withFile"/> resolves pdb file and line.</summary>
		private static StackFrame[] CaptureFrames(bool withFile) {
			try {
				return new StackTrace(2, withFile).GetFrames();
			} catch {
				return null;
			}
		}

		private const int MaxTraceFrames = 12;

		/// <summary>
		/// Text of a stack trace: the async plumbing (<see cref="IgnoreStack"/>) and the logging frames
		/// (<c>UnityEngine.Debug:Log (object,UnityEngine.Object)</c> and this class) are dropped, and only
		/// the first <see cref="MaxTraceFrames"/> frames are kept. With <paramref name="links"/> each
		/// location is wrapped in the console hyperlink markup, which opens the file at that line.
		/// </summary>
		private static string FormatTrace(StackFrame[] frames, bool links = false) {
			if (frames == null || frames.Length == 0)
				return null;

			var buffer = new StringBuilder(256);
			var written = 0;

			foreach (var frame in frames) {
				var method = frame.GetMethod();
				var name = method?.Name;

				if (name == null)
					continue;

				var type = method.DeclaringType;

				if (IsLoggingFrame(type) || ShouldSkipFrame(type?.Name ?? "", name))
					continue;

				if (written >= MaxTraceFrames) {
					buffer.Append("  ... ")
						.Append(type?.Name)
						.Append('.')
						.Append(name)
						.Append(Environment.NewLine);
					break;
				}

				buffer.Append("  at ")
					.Append(type?.FullName ?? "?")
					.Append('.')
					.Append(name);

				var file = frame.GetFileName();
				var line = frame.GetFileLineNumber();
				if (!string.IsNullOrEmpty(file) && line > 0) {
					buffer.Append(" (at ");

					if (links)
						buffer.Append("<link=\"href='")
							.Append(file)
							.Append("' line='")
							.Append(line)
							.Append("'>")
							.Append(file)
							.Append(':')
							.Append(line)
							.Append("</link>)");
					else
						buffer.Append(file)
							.Append(':')
							.Append(line)
							.Append(')');
				}

				buffer.Append(Environment.NewLine);
				written++;
			}

			return written == 0
				? null
				: buffer.ToString();
		}

		/// <summary>Frames of the logging chain itself, never useful in a trace.</summary>
		private static bool IsLoggingFrame(Type type) {
			if (type == null)
				return false;

			if (type == typeof(Logger) || type == typeof(ULogger))
				return true;

			var fullName = type.FullName;
			return fullName == "UnityEngine.Logger"
				|| fullName == "UnityEngine.LoggerWrapper";
		}

		/// <summary>Removes the Unity logging wrapper frames from a trace Unity handed us.</summary>
		private static string TrimTrace(string trace) {
			if (string.IsNullOrEmpty(trace))
				return null;

			var lines = trace.Split('\n');
			var buffer = new StringBuilder(trace.Length);
			var kept = 0;

			foreach (var raw in lines) {
				var line = raw.TrimEnd('\r');

				if (line.Length == 0)
					continue;

				if (line.Contains("UnityEngine.Debug:Log", StringComparison.Ordinal)
					|| line.Contains("Nox.CCK.Utils.Logger:", StringComparison.Ordinal))
					continue;

				buffer.Append(line).Append(Environment.NewLine);

				if (++kept >= MaxTraceFrames)
					break;
			}

			return kept == 0
				? null
				: buffer.ToString();
		}

		// == Unity console ==

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void HookUnityLogs() {
			ApplyConsoleStackTraceSettings();

			if (_unityLogsHooked)
				return;

			_unityLogsHooked = true;
			Application.logMessageReceived += OnUnityLog;
		}

		/// <summary>
		/// Mirrors Unity's own console lines into the Nox log so <c>latest.log</c> has the whole story:
		/// compile errors, warnings raised by other packages, asserts and exceptions. Plain logs are
		/// skipped, they are the noisy ones and Nox code already logs through this class.
		/// </summary>
		private static void OnUnityLog(string condition, string trace, UnityEngine.LogType type) {
			if (!CaptureUnityLogs || _capturingUnityLogs || _echoing > 0)
				return;

			if (type == UnityEngine.LogType.Log || string.IsNullOrEmpty(condition))
				return;

			if (condition.StartsWith("<b>[", StringComparison.Ordinal))
				return;

			_capturingUnityLogs = true;

			try {
				PrintCore(ConvertLogType(type), condition, null, "Unity", echo: false, traceOverride: TrimTrace(trace));
			} finally {
				_capturingUnityLogs = false;
			}
		}

		private static bool ShouldSkipFrame(string className, string methodName) {
			if (className.StartsWith("<"))
				return true;
			var fullName = $"{className}.{methodName}";
			for (var i = 0; i < IgnoreStack.Length; i++)
				if (fullName.Contains(IgnoreStack[i]))
					return true;
			return false;
		}

		private static string ParseToString(LogEntry entry) {
			var tagPart = string.IsNullOrEmpty(entry.Tag) ? "" : $" [<color=#{ColorFromTag(entry.Tag):X6}>{entry.Tag}</color>]";
			return $"<b>[<color=#{ColorFromType(entry.Type):X6}>{TypeName(entry.Type)}</color>]{tagPart}</b> {entry.Message}";
		}

		/// <summary>
		/// Uppercase display name of a log type. Kept as literals: the previous
		/// <c>type.ToString().ToUpperInvariant()</c> allocated two strings per log line
		/// and went through the culture-aware casing code path.
		/// </summary>
		public static string TypeName(LogType type) {
			switch (type) {
				case LogType.Debug: return "DEBUG";
				case LogType.Log: return "LOG";
				case LogType.Warning: return "WARNING";
				case LogType.Error: return "ERROR";
				case LogType.Assert: return "ASSERT";
				case LogType.Exception: return "EXCEPTION";
#if UNITY_EDITOR
				case LogType.Editor: return "EDITOR";
#endif
				default: return "LOG";
			}
		}

		private static int ColorFromTag(string tag) {
			if (string.IsNullOrEmpty(tag))
				return 0xFFFFFF;

			var hash = Hash.CRC32(tag);
			var r = (hash & 0xFF0000) >> 16;
			var g = (hash & 0x00FF00) >> 8;
			var b = (hash & 0x0000FF);
			return (r << 16) | (g << 8) | b;
		}

		private static int ColorFromType(LogType type) {
			return type switch {
				LogType.Error => 0xFF0000,
				LogType.Warning => 0xFFFF00,
				LogType.Log => 0xFFFFFF,
				LogType.Debug => 0x00FFFF,
				LogType.Assert => 0xFF00FF,
				LogType.Exception => 0xFF8000,
#if UNITY_EDITOR
				LogType.Editor => 0x00FF00,
#endif
				_ => 0xFFFFFF
			};
		}
	}

	public enum LogType {
		Debug,
		Log,
		Warning,
		Error,
		Assert,
		Exception,
#if UNITY_EDITOR
		Editor,
#endif
	}

	public class LogEntry {
		public LogType Type;
		public string Tag;
		public string Message;
		public Object Context;
		public DateTime Timestamp;
	}
}
