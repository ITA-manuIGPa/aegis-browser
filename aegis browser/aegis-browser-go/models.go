package models

import (
	"time"
)

// BrowserTab rappresenta lo stato di una scheda nel browser
type BrowserTab struct {
	Id            string
	Title         string
	Url           string
	IsNewTab      bool
	IsSleeping    bool
	IsLoading     bool
	IsInitialized bool
	BlockedCount  int
	LastActiveUtc time.Time
}

// Settings definisce le configurazioni del browser
type Settings struct {
	AccentColorHex       string
	ShowBookmarksBar     bool
	AutoSleepMinutes     int
	AutoSleepTabs        bool
	ShieldsEnabled       bool
	HttpsUpgrade         bool
	StripTrackingParams  bool
	StripCrossOriginReferer bool
	BlockPopups          bool
	BlockDangerousDownloads bool
	PhishingWarning      bool
	ClearDataOnExit      bool
	RestoreSessionOnStartup bool
	AggressiveLowRamMode bool
	AntiFingerprint      bool
	CosmeticFiltering    bool
}

// DownloadEntry traccia lo stato dei download
type DownloadEntry struct {
	FileName     string
	FilePath     string
	Url          string
	Status       string
	TimestampUtc string
}
