import-preview-dialog-title = Что изменит импорт
import-preview-dialog-text = Настройки будут заменены настройками из "{ $file }". Импортируйте только файлы, которым доверяете. Снимите галочку с CDN, прокси или серверов авторизации, чтобы оставить свои.
import-preview-dialog-changes = { $count ->
    [0] Без изменений
    [one] { $count } изменение
    [few] { $count } изменения
   *[other] { $count } изменений
}
import-preview-dialog-current = текущее значение
import-preview-dialog-new = после импорта
import-preview-dialog-other = Остальные настройки
import-preview-dialog-favorites = Добавится избранных серверов: { $count }
import-preview-dialog-notes = Заметок о серверах добавится: { $added }, будет перезаписано: { $replaced }
import-preview-dialog-nothing = Импортировать нечего: при таком выборе ваши данные не изменятся.
