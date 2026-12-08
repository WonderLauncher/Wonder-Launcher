// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"context"
	"crypto/sha512"
	"fmt"
	"io"
	"net/http"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"strings"
	"time"
)

const runtimeVersion = "10.0.15"

var compatible = regexp.MustCompile(`(?m)^Microsoft\.NETCore\.App 10\.0\.[0-9]+ \[`)

func hasRuntime(root string) bool {
	if !filepath.IsAbs(root) {
		return false
	}
	host := filepath.Join(root, hostName)
	if !isX64Host(host) {
		return false
	}
	ctx, cancel := context.WithTimeout(context.Background(), 8*time.Second)
	defer cancel()
	cmd := exec.CommandContext(ctx, host, "--list-runtimes")
	backgroundCommand(cmd)
	output, err := cmd.Output()
	return err == nil && compatible.Match(output)
}

func runtimeCandidates() []string {
	candidates := systemRuntimePaths()
	candidates = append(candidates, os.Getenv("DOTNET_ROOT_X64"), os.Getenv("DOTNET_ROOT"))
	if host, err := exec.LookPath(hostName); err == nil {
		if path, err := filepath.EvalSymlinks(host); err == nil {
			candidates = append(candidates, filepath.Dir(path))
		}
	}
	return candidates
}

func resolveRuntime(candidates []string, install string, status func(string)) (string, error) {
	seen := make(map[string]bool)
	for _, dir := range append(candidates, install) {
		if dir != "" && !seen[dir] && hasRuntime(dir) {
			return dir, nil
		}
		seen[dir] = true
	}
	parent := filepath.Dir(install)
	if err := os.MkdirAll(parent, 0700); err != nil {
		return "", err
	}
	status(fmt.Sprintf(tr("正在准备 Microsoft .NET %s x64…", "Preparing Microsoft .NET %s x64…"), runtimeVersion))
	unlock, err := lockDirectory(parent, ".runtime-install.lock")
	if err != nil {
		return "", err
	}
	defer unlock()
	if hasRuntime(install) {
		return install, nil
	}
	if _, err := os.Lstat(install); err == nil {
		return "", fmt.Errorf(tr("现有运行库无法使用。请先将此目录重命名，然后重新打开 Wonder：%s", "The installed runtime is unusable. Rename this folder, then reopen Wonder: %s"), install)
	} else if !os.IsNotExist(err) {
		return "", err
	}
	stage, err := os.MkdirTemp(parent, ".runtime-")
	if err != nil {
		return "", err
	}
	defer os.RemoveAll(stage)
	archive, err := os.CreateTemp(parent, ".download-")
	if err != nil {
		return "", err
	}
	defer os.Remove(archive.Name())
	defer archive.Close()
	if err := downloadRuntime(archive, status); err != nil {
		return "", err
	}
	if err := archive.Close(); err != nil {
		return "", err
	}
	status(tr("SHA-512 校验通过，正在安装运行库…", "SHA-512 verified. Installing the runtime…"))
	if err := unpackRuntime(archive.Name(), stage); err != nil {
		return "", err
	}
	if !hasRuntime(stage) {
		return "", fmt.Errorf("%s", tr("下载的 .NET 运行库无法在本机运行，请检查本系统的 .NET 10 原生依赖", "The downloaded .NET runtime cannot run on this computer. Check the system's native .NET 10 dependencies."))
	}
	if err := os.Rename(stage, install); err != nil {
		return "", err
	}
	return install, nil
}

func downloadRuntime(target *os.File, status func(string)) error {
	transport := http.DefaultTransport.(*http.Transport).Clone()
	transport.ResponseHeaderTimeout = 45 * time.Second
	defer transport.CloseIdleConnections()
	client := &http.Client{
		Transport: transport,
		CheckRedirect: func(req *http.Request, via []*http.Request) error {
			if req.URL.Scheme != "https" || len(via) >= 10 {
				return fmt.Errorf("%s", tr("运行库下载地址重定向无效", "The runtime download redirect is invalid."))
			}
			return nil
		},
	}
	ctx, cancel := context.WithCancelCause(context.Background())
	defer cancel(nil)
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, runtimeURL, nil)
	if err != nil {
		return err
	}
	response, err := client.Do(request)
	if err != nil {
		return err
	}
	defer response.Body.Close()
	if response.StatusCode != http.StatusOK {
		return fmt.Errorf(tr("微软运行库下载失败：%s", "The Microsoft runtime download failed: %s"), response.Status)
	}
	const idleTimeout = 2 * time.Minute
	idle := time.AfterFunc(idleTimeout, func() {
		cancel(fmt.Errorf("%s", tr("运行库下载连续两分钟未收到数据，请重新打开 Wonder 重试", "The runtime download received no data for two minutes. Reopen Wonder to retry.")))
	})
	defer idle.Stop()
	status(fmt.Sprintf(tr("正在从微软下载 .NET %s…", "Downloading .NET %s from Microsoft…"), runtimeVersion))
	digest := sha512.New()
	writer := io.MultiWriter(target, digest)
	buffer := make([]byte, 128*1024)
	var received int64
	var last time.Time
	for {
		n, readErr := response.Body.Read(buffer)
		if n > 0 {
			idle.Reset(idleTimeout)
			if _, err := writer.Write(buffer[:n]); err != nil {
				return err
			}
			received += int64(n)
			if time.Since(last) >= time.Second {
				label := fmt.Sprintf(tr("正在下载 .NET：%.1f MiB", "Downloading .NET: %.1f MiB"), float64(received)/(1024*1024))
				if response.ContentLength > 0 {
					label += fmt.Sprintf(" (%d%%)", received*100/response.ContentLength)
				}
				status(label)
				last = time.Now()
			}
		}
		if readErr == io.EOF {
			break
		}
		if readErr != nil {
			if cause := context.Cause(ctx); cause != nil {
				return cause
			}
			return readErr
		}
	}
	if !strings.EqualFold(fmt.Sprintf("%x", digest.Sum(nil)), runtimeSHA512) {
		return fmt.Errorf("%s", tr("微软运行库 SHA-512 校验失败，请重新打开 Wonder 以重试", "The Microsoft runtime failed SHA-512 verification. Reopen Wonder to retry."))
	}
	return nil
}
