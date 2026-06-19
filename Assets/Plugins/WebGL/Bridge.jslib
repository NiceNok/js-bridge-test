mergeInto(LibraryManager.library, {

  // Отправка события родительской странице Honeytoons (Unity в iframe).
  // Сообщение: { type: <eventName>, payload: {...} }.
  Bridge_Emit: function(eventNamePtr, payloadJsonPtr) {
    var eventName = UTF8ToString(eventNamePtr);
    var payloadJson = UTF8ToString(payloadJsonPtr);

    var payload;
    try { payload = JSON.parse(payloadJson); }
    catch (e) { payload = payloadJson; }

    if (!window.parent || window.parent === window) {
      console.warn('[Bridge] not in iframe — emit skipped:', eventName);
      return;
    }

    // Отправляем на origin родителя. Если уже получали входящее сообщение —
    // отвечаем ровно туда (покрывает прод + тестовые домены без правок).
    // Иначе фоллбэк на known-origin Honeytoons.
    var targetOrigin = window.__parentOrigin || 'https://ht-2612-develop.dev-ht.prokit.me';

    try {
      window.parent.postMessage({ type: eventName, payload: payload }, targetOrigin);
      console.log('[Bridge] send -> parent:', eventName, payload);
    } catch (e) {
      console.error('[Bridge] postMessage to parent failed:', e);
    }
  },

  // Подписка на входящие события от родителя.
  // eventNamesJson — JSON-массив строк, например
  // ["honeytoon:payment:approved","honeytoon:payment:declined"].
  Bridge_Listen: function(eventNamesJsonPtr) {
    var eventNamesJson = UTF8ToString(eventNamesJsonPtr);
    var eventNames;
    try { eventNames = JSON.parse(eventNamesJson); }
    catch (e) { console.error('[Bridge] bad names list:', e); return; }

    window.__bridgeAllowed = window.__bridgeAllowed || {};
    eventNames.forEach(function(n) { window.__bridgeAllowed[n] = true; });

    if (window.__bridgePostMessageBound) {
      console.log('[Bridge] listener already bound, added:', eventNames);
      return;
    }

    // Разрешённые origin родителя. Добавь сюда тестовые/staging домены.
    var ALLOWED_ORIGINS = [
      'https://ht-2612-develop.dev-ht.prokit.me'
      // ,'https://staging.honeytoons.com'
      // ,'http://localhost:3000'
    ];

    window.addEventListener('message', function(e) {
      // Принимаем только от доверенного origin Honeytoons.
      //TODO if (ALLOWED_ORIGINS.indexOf(e.origin) === -1) return;

      var data = e.data;
      if (!data || !data.type) return;
      if (!window.__bridgeAllowed[data.type]) return;

      // Запоминаем origin родителя — Bridge_Emit будет отвечать сюда же.
      window.__parentOrigin = e.origin;

      var envelope = JSON.stringify({ event: data.type, payload: data.payload });
      SendMessage('Bridge', 'OnBridgeEvent', envelope);
    });

    window.__bridgePostMessageBound = true;
    console.log('[Bridge] listening (iframe) for:', eventNames);
  }

});
