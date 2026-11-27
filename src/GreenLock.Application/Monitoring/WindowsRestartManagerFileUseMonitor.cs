using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GreenLock.Application.Monitoring;

/// <summary>
/// Implements handle and file lock monitoring using the Windows Restart Manager API (rstrtmgr.dll)
/// supplemented by direct sharing-violation probes per DBSS Section 10.3 and APIIS Section 13.2.
/// </summary>
public sealed class WindowsRestartManagerFileUseMonitor : IFileUseMonitor
{
    private const int CCH_RM_MAX_APP_NAME = 255;
    private const int CCH_RM_MAX_SVC_NAME = 63;
    private const int ERROR_MORE_DATA = 234;
    private const int ERROR_SUCCESS = 0;

    // Win32 Sharing & Lock violation error codes
    private const int ERROR_SHARING_VIOLATION = 32;
    private const int ERROR_LOCK_VIOLATION = 33;

    public Task<FileUseSnapshot> GetUseSnapshotAsync(
        Guid sessionId,
        string directoryPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);

        if (!Directory.Exists(directoryPath))
        {
            return Task.FromResult(new FileUseSnapshot(sessionId, IsInUse: false, Array.Empty<ProcessLockInfo>()));
        }

        string[] files;
        try
        {
            files = Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories);
        }
        catch (Exception)
        {
            files = Array.Empty<string>();
        }

        return GetUseSnapshotInternalAsync(sessionId, files, cancellationToken);
    }

    public Task<IReadOnlyList<ProcessLockInfo>> CheckFileLocksAsync(
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);

        if (filePaths.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<ProcessLockInfo>>(Array.Empty<ProcessLockInfo>());
        }

        var locks = QueryLocksForFiles(filePaths, cancellationToken);
        return Task.FromResult<IReadOnlyList<ProcessLockInfo>>(locks);
    }

    private async Task<FileUseSnapshot> GetUseSnapshotInternalAsync(
        Guid sessionId,
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken)
    {
        var locks = await CheckFileLocksAsync(filePaths, cancellationToken).ConfigureAwait(false);
        return new FileUseSnapshot(sessionId, locks.Count > 0, locks);
    }

    private static List<ProcessLockInfo> QueryLocksForFiles(
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken)
    {
        var lockList = new List<ProcessLockInfo>();

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Fallback for non-Windows: probe each file with exclusive sharing
            foreach (var file in filePaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsFileLockedBySharingProbe(file))
                {
                    lockList.Add(new ProcessLockInfo(-1, "External Process", file));
                }
            }
            return lockList;
        }

        // On Windows: query via Restart Manager API first
        foreach (var file in filePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!File.Exists(file))
            {
                continue;
            }

            var rmProcesses = QueryRestartManagerForFile(file);
            if (rmProcesses.Count > 0)
            {
                foreach (var p in rmProcesses)
                {
                    lockList.Add(new ProcessLockInfo(p.ProcessId, p.ProcessName, file));
                }
            }
            else
            {
                // Supplemental check: direct sharing violation probe
                if (IsFileLockedBySharingProbe(file))
                {
                    lockList.Add(new ProcessLockInfo(-1, "External Process (Handle Locked)", file));
                }
            }
        }

        return lockList;
    }

    private static List<(int ProcessId, string ProcessName)> QueryRestartManagerForFile(string filePath)
    {
        var results = new List<(int ProcessId, string ProcessName)>();
        string sessionKey = Guid.NewGuid().ToString();

        int res = RmStartSession(out uint sessionHandle, 0, sessionKey);
        if (res != ERROR_SUCCESS)
        {
            return results;
        }

        try
        {
            string[] resources = [filePath];
            res = RmRegisterResources(sessionHandle, (uint)resources.Length, resources, 0, null, 0, null);
            if (res != ERROR_SUCCESS)
            {
                return results;
            }

            uint pnProcInfoNeeded = 0;
            uint pnProcInfo = 0;
            uint lpdwRebootReasons = 0;

            // First call to determine buffer size needed
            res = RmGetList(sessionHandle, out pnProcInfoNeeded, ref pnProcInfo, null, out lpdwRebootReasons);
            if (res == ERROR_MORE_DATA && pnProcInfoNeeded > 0)
            {
                var processInfo = new RM_PROCESS_INFO[pnProcInfoNeeded];
                pnProcInfo = pnProcInfoNeeded;

                res = RmGetList(sessionHandle, out pnProcInfoNeeded, ref pnProcInfo, processInfo, out lpdwRebootReasons);
                if (res == ERROR_SUCCESS)
                {
                    for (int i = 0; i < pnProcInfo; i++)
                    {
                        int pid = processInfo[i].Process.dwProcessId;
                        string appName = processInfo[i].strAppName;

                        if (string.IsNullOrWhiteSpace(appName))
                        {
                            try
                            {
                                using var proc = Process.GetProcessById(pid);
                                appName = proc.ProcessName;
                            }
                            catch
                            {
                                appName = $"PID_{pid}";
                            }
                        }

                        results.Add((pid, appName));
                    }
                }
            }
        }
        catch
        {
            // Best effort handle query
        }
        finally
        {
            RmEndSession(sessionHandle);
        }

        return results;
    }

    private static bool IsFileLockedBySharingProbe(string filePath)
    {
        try
        {
            var attributes = File.GetAttributes(filePath);
            var access = attributes.HasFlag(FileAttributes.ReadOnly) ? FileAccess.Read : FileAccess.ReadWrite;
            using var stream = new FileStream(filePath, FileMode.Open, access, FileShare.None);
            return false;
        }
        catch (IOException ioEx)
        {
            int errorCode = Marshal.GetHRForException(ioEx) & 0xFFFF;
            if (errorCode == ERROR_SHARING_VIOLATION || errorCode == ERROR_LOCK_VIOLATION)
            {
                return true;
            }

            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }

    #region P/Invoke Definitions

    [StructLayout(LayoutKind.Sequential)]
    private struct RM_UNIQUE_PROCESS
    {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    private enum RM_APP_TYPE
    {
        RmUnknownApp = 0,
        RmMainWindow = 1,
        RmOtherWindow = 2,
        RmService = 3,
        RmExplorer = 4,
        RmConsole = 5,
        RmCritical = 1000
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RM_PROCESS_INFO
    {
        public RM_UNIQUE_PROCESS Process;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_APP_NAME + 1)]
        public string strAppName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CCH_RM_MAX_SVC_NAME + 1)]
        public string strServiceShortName;

        public RM_APP_TYPE ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;

        [MarshalAs(UnmanagedType.Bool)]
        public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, uint dwSessionFlags, string strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(
        uint pSessionHandle,
        uint nFiles,
        string[]? rgsFilenames,
        uint nApplications,
        [In] RM_UNIQUE_PROCESS[]? rgApplications,
        uint nServices,
        string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(
        uint dwSessionHandle,
        out uint pnProcInfoNeeded,
        ref uint pnProcInfo,
        [In, Out] RM_PROCESS_INFO[]? rgAffectedApps,
        out uint lpdwRebootReasons);

    #endregion
}
