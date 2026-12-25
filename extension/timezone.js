/* US Guard browser timezone alignment (MAIN world, document_start, all frames).
 * Adapted from the existing ClaudeGuard spoof.js in this workspace and the
 * MIT-licensed GeoMirror project (https://github.com/Azurboy/geomirror):
 *  - native-looking patched functions via nativize()
 *  - DST-aware America/Los_Angeles offset computed with Intl
 *  - no language/font/WebRTC changes here; language stays Chinese on purpose.
 */
(() => {
  'use strict';

  const TZ = 'America/Los_Angeles';
  const NativeDateTimeFormat = Intl.DateTimeFormat;
  const nativeGetTimezoneOffset = Date.prototype.getTimezoneOffset;
  const nativeToLocaleString = Date.prototype.toLocaleString;
  const nativeToLocaleDateString = Date.prototype.toLocaleDateString;
  const nativeToLocaleTimeString = Date.prototype.toLocaleTimeString;
  const nativeGetFullYear = Date.prototype.getFullYear;
  const nativeGetMonth = Date.prototype.getMonth;
  const nativeGetDate = Date.prototype.getDate;
  const nativeGetDay = Date.prototype.getDay;
  const nativeGetHours = Date.prototype.getHours;
  const nativeGetMinutes = Date.prototype.getMinutes;
  const nativeGetSeconds = Date.prototype.getSeconds;
  const nativeGetMilliseconds = Date.prototype.getMilliseconds;
  const nativeGetYear = Date.prototype.getYear;

  function nativize(fn, name) {
    try { Object.defineProperty(fn, 'name', { value: name, configurable: true }); } catch (_) {}
    try {
      const nativeText = `function ${name}() { [native code] }`;
      Object.defineProperty(fn, 'toString', { value: () => nativeText, configurable: true });
    } catch (_) {}
    return fn;
  }

  function laParts(date) {
    const dtf = new NativeDateTimeFormat('en-US', {
      timeZone: TZ,
      hourCycle: 'h23',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit'
    });
    const parts = {};
    for (const p of dtf.formatToParts(date)) {
      if (p.type !== 'literal') parts[p.type] = p.value;
    }
    return {
      year: Number(parts.year),
      month: Number(parts.month),
      day: Number(parts.day),
      hour: Number(parts.hour) % 24,
      minute: Number(parts.minute),
      second: Number(parts.second)
    };
  }

  function laOffsetMinutes(date) {
    if (!(date instanceof Date) || Number.isNaN(date.getTime())) {
      return nativeGetTimezoneOffset.call(date);
    }
    const p = laParts(date);
    const asUtc = Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute, p.second);
    const actual = Math.floor(date.getTime() / 1000) * 1000;
    // JS getTimezoneOffset = UTC - local, so Los Angeles (UTC-8) returns +480.
    return -Math.round((asUtc - actual) / 60000);
  }

  // Force the default IANA zone for every Intl.DateTimeFormat instance.
  const argsForLA = (args) => {
    const a = Array.from(args);
    const first = a[0];
    const firstIsOptions = first && typeof first === 'object' && !Array.isArray(first) &&
      !(first instanceof NativeDateTimeFormat);
    const optionsIndex = firstIsOptions ? 0 : 1;
    if (optionsIndex === 0) {
      a[0] = Object.assign({}, a[0], { timeZone: TZ });
    } else {
      const opts = a[1] && typeof a[1] === 'object' ? Object.assign({}, a[1]) : {};
      opts.timeZone = TZ;
      a[1] = opts;
    }
    return a;
  };

  try {
    Intl.DateTimeFormat = new Proxy(NativeDateTimeFormat, {
      construct(target, args) {
        return Reflect.construct(target, argsForLA(args), target);
      },
      apply(target, thisArg, args) {
        return Reflect.construct(target, argsForLA(args), target);
      }
    });
  } catch (_) {
    // Keep native Intl if the browser refuses reassignment.
  }

  const fakeGetTimezoneOffset = nativize(function getTimezoneOffset() {
    return laOffsetMinutes(this);
  }, 'getTimezoneOffset');
  try { Date.prototype.getTimezoneOffset = fakeGetTimezoneOffset; } catch (_) {}

  const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
  const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  const pad = (n) => String(n).padStart(2, '0');

  function zoneLabel(offset) {
    return offset === 420 ? 'Pacific Daylight Time' : 'Pacific Standard Time';
  }

  function timeStringFor(date) {
    if (Number.isNaN(date.getTime())) return 'Invalid Date';
    const p = laParts(date);
    const offset = laOffsetMinutes(date);
    const sign = offset <= 0 ? '+' : '-';
    const abs = Math.abs(offset);
    return `${pad(p.hour)}:${pad(p.minute)}:${pad(p.second)} GMT${sign}${pad(Math.floor(abs / 60))}${pad(abs % 60)} (${zoneLabel(offset)})`;
  }

  try {
    Date.prototype.toString = nativize(function toString() {
      if (Number.isNaN(this.getTime())) return 'Invalid Date';
      const p = laParts(this);
      const offset = laOffsetMinutes(this);
      const sign = offset <= 0 ? '+' : '-';
      const abs = Math.abs(offset);
      const dow = new Date(Date.UTC(p.year, p.month - 1, p.day)).getUTCDay();
      return `${DAYS[dow]} ${MONTHS[p.month - 1]} ${pad(p.day)} ${p.year} ${pad(p.hour)}:${pad(p.minute)}:${pad(p.second)} GMT${sign}${pad(Math.floor(abs / 60))}${pad(abs % 60)} (${zoneLabel(offset)})`;
    }, 'toString');

    Date.prototype.toTimeString = nativize(function toTimeString() {
      return timeStringFor(this);
    }, 'toTimeString');

    Date.prototype.toDateString = nativize(function toDateString() {
      if (Number.isNaN(this.getTime())) return 'Invalid Date';
      const p = laParts(this);
      const dow = new Date(Date.UTC(p.year, p.month - 1, p.day)).getUTCDay();
      return `${DAYS[dow]} ${MONTHS[p.month - 1]} ${pad(p.day)} ${p.year}`;
    }, 'toDateString');
  } catch (_) {}

  function withZone(locales, options) {
    const o = Object.assign({}, options || {});
    if (!o.timeZone) o.timeZone = TZ;
    return [locales, o];
  }

  try {
    Date.prototype.toLocaleString = nativize(function toLocaleString(locales, options) {
      const [l, o] = withZone(locales, options);
      return nativeToLocaleString.call(this, l, o);
    }, 'toLocaleString');

    Date.prototype.toLocaleDateString = nativize(function toLocaleDateString(locales, options) {
      const [l, o] = withZone(locales, options);
      return nativeToLocaleDateString.call(this, l, o);
    }, 'toLocaleDateString');

    Date.prototype.toLocaleTimeString = nativize(function toLocaleTimeString(locales, options) {
      const [l, o] = withZone(locales, options);
      return nativeToLocaleTimeString.call(this, l, o);
    }, 'toLocaleTimeString');
  } catch (_) {}

  // Local-time getters: make getHours()/getDate()/etc. agree with Los Angeles,
  // otherwise pages reading getHours() would still see the host's UTC+8 clock.
  try {
    Date.prototype.getFullYear = nativize(function getFullYear() {
      return laParts(this).year;
    }, 'getFullYear');
    Date.prototype.getMonth = nativize(function getMonth() {
      return laParts(this).month - 1;
    }, 'getMonth');
    Date.prototype.getDate = nativize(function getDate() {
      return laParts(this).day;
    }, 'getDate');
    Date.prototype.getDay = nativize(function getDay() {
      const p = laParts(this);
      return new Date(Date.UTC(p.year, p.month - 1, p.day)).getUTCDay();
    }, 'getDay');
    Date.prototype.getHours = nativize(function getHours() {
      return laParts(this).hour;
    }, 'getHours');
    Date.prototype.getMinutes = nativize(function getMinutes() {
      return laParts(this).minute;
    }, 'getMinutes');
    Date.prototype.getSeconds = nativize(function getSeconds() {
      return laParts(this).second;
    }, 'getSeconds');
    Date.prototype.getMilliseconds = nativize(function getMilliseconds() {
      return this.getUTCMilliseconds();
    }, 'getMilliseconds');
    Date.prototype.getYear = nativize(function getYear() {
      return laParts(this).year - 1900;
    }, 'getYear');
  } catch (_) {}
})();
