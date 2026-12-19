.PHONY: up down test lint

up:
	docker compose up -d --build --wait

down:
	docker compose down -v

test:
	cd backend-api && pytest
	cd match-server && go test -race ./...

lint:
	cd backend-api && ruff check .
	cd match-server && test -z "$$(gofmt -l .)" && go vet ./...
