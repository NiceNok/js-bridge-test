# JSBridge Local Test Host

Симулирует родительскую страницу Honeytoons с Unity-билдом в iframe.

## Подготовка

1. В Unity: **Edit → Project Settings → Player → Publishing Settings → Compression Format → Disabled**
2. **File → Build Settings → Build** → выбери папку `test-host/Build/`

## Запуск

```bash
# Node (рекомендуется)
npx serve test-host

# Python
python -m http.server 8080 --directory test-host
```

Открой `http://localhost:3000` (или `8080`).

## Что тестируем

| Шаг | Действие | Ожидаемый результат |
|-----|----------|---------------------|
| 1 | Unity загрузился | Статус "Unity running ✓", в логе появляются сообщения от Bridge |
| 2 | Нажать SPEND в Unity UI | В логе хоста появляется `← Unity unity:payment:spend` с payload |
| 3 | Нажать **Send approved** на хосте | В Unity UI появляется `← honeytoon:payment:approved` |
| 4 | Нажать **Send declined** на хосте | В Unity UI появляется `← honeytoon:payment:declined` |

## Структура сообщений

**Unity → Host** (postMessage от iframe к родителю):
```json
{
  "type": "unity:payment:spend",
  "payload": { "user": 12345, "amount": 8, "request_id": "uuid-v4" }
}
```

**Host → Unity** (postMessage от родителя в iframe):
```json
{
  "type": "honeytoon:payment:approved",
  "payload": { "user": 12345, "new_balance": 92, "request_id": "same-uuid" }
}
```
