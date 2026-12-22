package shield

import (
	"strings"
)

// ShieldEngine gestisce il blocco di tracker e pubblicità
type ShieldEngine struct {
	BlocklistPath   string
	RemoteListPath  string
	Rules           []string
}

func NewShieldEngine(blocklistPath, remotePath string) *ShieldEngine {
	return &ShieldEngine{
		BlocklistPath:  blocklistPath,
		RemoteListPath: remotePath,
	}
}

// NormalizeHost estrae l'host da una URL
func NormalizeHost(url string) string {
	if strings.HasPrefix(url, "http://") {
		url = strings.TrimPrefix(url, "http://")
	} else if strings.HasPrefix(url, "https://") {
		url = strings.TrimPrefix(url, "https://")
	}
	idx := strings.Index(url, "/")
	if idx != -1 {
		url = url[:idx]
	}
	return url
}

// ShouldBlockRequest controlla se una risorsa debba essere bloccata
func (se *ShieldEngine) ShouldBlockRequest(reqUrl, pageUrl string) (bool, string) {
	// Implementazione semplificata della logica di blocco
	// In un'implementazione reale, qui caricheresti la lista in memoria
	return false, ""
}
