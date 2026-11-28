"""Initializes per-language resources.resw files for all user-facing strings.

Run from anywhere: python -I packaging/gen-resw.py
Template initializer semantics: creates a language's resources.resw only when
it does not exist yet, so hand-edited translations are never overwritten. The
resw files themselves are the source of truth once created.
"""
from pathlib import Path

# Printer queue display name.
QUEUE_NAMES = {
    'en-US':  'Print2Pic',
    'zh-Hans': 'Print2Pic 图片打印机',
    'zh-Hant': 'Print2Pic 圖片印表機',
    'ja':     'Print2Pic 画像プリンター',
    'ko':     'Print2Pic 이미지 프린터',
    'de':     'Print2Pic-Bilddrucker',
    'fr':     "Print2Pic (imprimante d'images)",
    'es':     'Print2Pic (impresora de imágenes)',
    'it':     'Print2Pic (stampante di immagini)',
    'pt':     'Print2Pic (impressora de imagens)',
    'ru':     'Print2Pic (принтер изображений)',
    'nl':     'Print2Pic (afbeeldingenprinter)',
    'pl':     'Print2Pic (drukarka obrazów)',
    'tr':     'Print2Pic (görüntü yazıcısı)',
    'cs':     'Print2Pic (tiskárna obrázků)',
    'ar':     'Print2Pic (طابعة الصور)',
}

# Toast shown after the print job completes. {0} = image count, {1} = folder.
TOAST_COMPLETED = {
    'en-US':  'Saved {0} image(s) to {1}',
    'zh-Hans': '已保存 {0} 张图片到 {1}',
    'zh-Hant': '已儲存 {0} 張圖片到 {1}',
    'ja':     '{0} 枚の画像を保存しました: {1}',
    'ko':     '이미지 {0}장을 저장했습니다: {1}',
    'de':     '{0} Bild(er) in „{1}" gespeichert',
    'fr':     "{0} image(s) enregistrée(s) dans {1}",
    'es':     '{0} imagen(es) guardadas en {1}',
    'it':     '{0} immagine/i salvate in {1}',
    'pt':     '{0} imagem(ns) salva(s) em {1}',
    'ru':     'Сохранено изображений: {0} (папка {1})',
    'nl':     '{0} afbeelding(en) opgeslagen in {1}',
    'pl':     'Zapisano obrazów: {0} w folderze {1}',
    'tr':     '{0} görüntü kaydedildi: {1}',
    'cs':     'Uloženo obrázků: {0} do složky {1}',
    'ar':     'تم حفظ {0} من الصور في {1}',
}

# Toast shown when the print job could not be saved as images. {0} = reason.
TOAST_FAILED = {
    'en-US':  'Saving print output as images failed: {0}',
    'zh-Hans': '打印保存为图片失败：{0}',
    'zh-Hant': '列印儲存為圖片失敗：{0}',
    'ja':     '画像としての保存に失敗しました: {0}',
    'ko':     '이미지 저장에 실패했습니다: {0}',
    'de':     'Speichern als Bild fehlgeschlagen: {0}',
    'fr':     "Échec de l'enregistrement en images : {0}",
    'es':     'Error al guardar como imágenes: {0}',
    'it':     'Salvataggio come immagini non riuscito: {0}',
    'pt':     'Falha ao salvar como imagens: {0}',
    'ru':     'Не удалось сохранить печать как изображения: {0}',
    'nl':     'Opslaan als afbeeldingen mislukt: {0}',
    'pl':     'Zapisywanie wydruku jako obrazów nie powiodło się: {0}',
    'tr':     'Yazdırmayı görüntü olarak kaydetme başarısız: {0}',
    'cs':     'Uložení tisku jako obrázky se nezdařilo: {0}',
    'ar':     'فشل حفظ الطباعة كصور: {0}',
}

TEMPLATE = '''<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="PrinterName">
    <value>{queue}</value>
  </data>
  <data name="ToastCompletedBody">
    <value>{completed}</value>
  </data>
  <data name="ToastFailedBody">
    <value>{failed}</value>
  </data>
</root>
'''

base = Path(__file__).resolve().parent / 'strings'
created = updated = skipped = 0
for tag in QUEUE_NAMES:
    folder = base / tag
    folder.mkdir(parents=True, exist_ok=True)
    target = folder / 'resources.resw'
    rendered = TEMPLATE.format(
        queue=QUEUE_NAMES[tag],
        completed=TOAST_COMPLETED[tag],
        failed=TOAST_FAILED[tag])
    if target.exists():
        current = target.read_text(encoding='utf-8')
        if 'ToastCompletedBody' in current:
            skipped += 1
            print(f'{tag}: exists with toast keys, left untouched')
            continue
        # Merge: append the toast keys to the existing file before </root>.
        merged = current.replace('</root>', rendered.split('<root>', 1)[1])
        target.write_text(merged, encoding='utf-8')
        updated += 1
        print(f'{tag}: merged toast keys')
        continue
    target.write_text(rendered, encoding='utf-8')
    created += 1
    print(f'{tag}: created')
print(f'done (created={created}, merged={updated}, skipped={skipped})')
