FROM golang:1.27.5-alpine AS builder
WORKDIR /src
COPY go.mod .
COPY cmd ./cmd
COPY internal ./internal
RUN go mod tidy && CGO_ENABLED=0 GOOS=linux go build -ldflags="-s -w" -o /out/match-server ./cmd/match-server

FROM alpine:3.20
RUN addgroup -S appgroup && adduser -S appuser -G appgroup
COPY --from=builder /out/match-server /usr/local/bin/match-server
USER appuser
EXPOSE 7777/udp 8082/tcp
HEALTHCHECK --interval=10s --timeout=3s --start-period=5s --retries=3 \
  CMD wget -qO- http://127.0.0.1:8082/healthz || exit 1
ENTRYPOINT ["/usr/local/bin/match-server"]
