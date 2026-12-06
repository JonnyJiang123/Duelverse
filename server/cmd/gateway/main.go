package main

import (
	"context"
	"flag"
	"log"
	"net/http"
	"os"
	"os/signal"
	"syscall"
	"time"

	"duelverse/server/gateway"
)

func main() {
	address := flag.String("addr", "127.0.0.1:8080", "HTTP listen address")
	workerBinary := flag.String("duel-worker", "", "optional authoritative duel worker executable")
	contentRoot := flag.String("content-root", "", "card pack parent directory for the duel worker")
	sharedScripts := flag.String("shared-scripts", "", "shared Ignis scripts directory for the duel worker")
	workerTestMode := flag.Bool("duel-worker-test-mode", false, "enable deterministic worker validation hooks")
	flag.Parse()

	options := gateway.Options{
		Worker: gateway.WorkerOptions{
			Binary:        *workerBinary,
			ContentRoot:   *contentRoot,
			SharedScripts: *sharedScripts,
			TestMode:      *workerTestMode,
		},
	}
	if *workerTestMode {
		options.Worker.TestSetCard = &gateway.WorkerTestSetCard{
			Team:     1,
			Code:     90000022,
			Location: 8,
			Sequence: 0,
			Position: 8,
		}
	}
	gatewayServer := gateway.NewServerWithOptions(options)
	server := &http.Server{
		Addr:              *address,
		Handler:           gatewayServer.Routes(),
		ReadHeaderTimeout: 5 * time.Second,
	}
	log.Printf("Duelverse gateway listening on http://%s", *address)
	serveErrors := make(chan error, 1)
	go func() { serveErrors <- server.ListenAndServe() }()

	signals := make(chan os.Signal, 1)
	signal.Notify(signals, os.Interrupt, syscall.SIGTERM)
	select {
	case err := <-serveErrors:
		if err != nil && err != http.ErrServerClosed {
			gatewayServer.Close()
			log.Fatal(err)
		}
	case <-signals:
		shutdownContext, cancel := context.WithTimeout(context.Background(), 5*time.Second)
		defer cancel()
		_ = server.Shutdown(shutdownContext)
	}
	gatewayServer.Close()
}
