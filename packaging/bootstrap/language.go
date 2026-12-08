// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
package main

import (
	"encoding/json"
	"io"
	"os"
	"path/filepath"
)

var useEnglish = systemUsesEnglish()

func loadLanguage(portable string) {
	file, err := os.Open(filepath.Join(portable, "WonderData", "settings.json"))
	if err != nil {
		return
	}
	defer file.Close()
	var preferences struct {
		Language string `json:"language"`
	}
	if json.NewDecoder(io.LimitReader(file, 64*1024)).Decode(&preferences) != nil {
		return
	}
	switch preferences.Language {
	case "Chinese":
		useEnglish = false
	case "English":
		useEnglish = true
	}
}

func tr(chinese, english string) string {
	if useEnglish {
		return english
	}
	return chinese
}
