# Enerji ve Balık Otomasyonu

Metin2 için Windows masaüstü uygulaması. Balık modu ekrandaki yemi, oltayı ve mini oyun alanını tanıyıp fare ve klavye girdileriyle balık tutma döngüsünü yürütür. Enerji modu, kaydettiğiniz şablonlardan silah satıcısını ve envanterdeki eşyaları tanır, bıçak satın alma ve Büyülü Çekiç ile sökme işlemlerini yürütür.

Proje geliştirmeye ve katkıya açıktır. Oyun arayüzünün dili, görünümü, pencere boyutu ve Windows ekran ölçeği görsel eşleşmeleri etkileyebilir. Bir algılama sorunu bildirirken bu dört bilgiyi eklemeniz hatanın yeniden incelenmesini kolaylaştırır.

## Kaynak sürümü

Bu sürüm C# kodunu, yerel paneli ve tanıma şablonlarını içerir. Önceden derlenmiş EXE ve DLL dosyaları, yerel ayarlar, ekran kayıtları ve kullanıcı profilleri dahil değildir. Harici yardımcı dosyalara bağlı özellikler eksik kalabilir. Yalnızca otomasyona izin verilen ortamlarda kullanın. İlk deneme için yerel simülatörü tercih edin.

## Kurulum

1. 64 bit Windows üzerinde .NET 9 SDK'nın Windows x64 sürümünü kurun. Proje `net9.0-windows` hedefini kullanır. .NET 9'un destek süresi dolduğu için desteklenen bir .NET sürümüne geçiş geliştirme önceliklerinden biridir. [Microsoft .NET 9 indirme sayfası](https://dotnet.microsoft.com/en-us/download/dotnet/9.0)
2. Balık paneli Microsoft Edge WebView2 Runtime kullanır. Bilgisayarınızda eksikse Evergreen Runtime'ı kurun. [Microsoft WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)
3. Projeyi indirin. PowerShell'i `EnerjiVeBalikOtomasyonu.csproj` dosyasının bulunduğu klasörde açıp aşağıdaki komutları çalıştırın.

```powershell
dotnet restore .\EnerjiVeBalikOtomasyonu.csproj
dotnet build .\EnerjiVeBalikOtomasyonu.csproj -c Release --no-restore
dotnet run --project .\EnerjiVeBalikOtomasyonu.csproj -c Release --no-build
```

İlk pencerede **Balık Otomasyonu** veya **Enerji Otomasyonu** seçilir. Uygulama anahtar ya da hesap etkinleştirmesi istemez. Görüntü şablonları derleme sırasında çıktı dizinine kopyalanır.

## Balık otomasyonu

1. Açılış menüsünden **Balık Otomasyonu**'nu seçin. Yerel bir örnek görmek için Windows bildirim alanındaki uygulama simgesine sağ tıklayıp balık test simülatörünü açın. Tarayıcıdaki solucana sağ tıklayıp oltayı kullanarak mini oyunu ve isabet sayacını gözlemleyebilirsiniz.
2. Oyunla kullanırken oyun penceresini görünür tutun. Panelde kullanacağınız yemi seçin. Belirli balıkları hedeflemek için filtrede türleri işaretleyin. Tüm türler için **Bütün Balıkları Tut** seçeneğini kullanın ve ayarları kaydedin.
3. **Ekranı Test Et** düğmesi bulunan şablonları olay kaydına yazar. Yem ve olta görünürken sonucu kontrol edin. **Botu Başlat** veya **F5** ile çalıştırın. **Durdur** veya **F6** ile durdurun. Uygulamayı kapatmak için bildirim alanındaki menüden **Tamamen Çıkış Yap**'ı seçebilirsiniz.

## Enerji otomasyonu

1. **Enerji Otomasyonu**'nu açın. Oyun penceresini kullanacağınız boyuta getirin. Silah satıcısını ekranda görünür tutup **Örnek ekle** ile gövdesini çerçeveleyin. Farklı açılardan örnek ekleyebilirsiniz.
2. **Şablon yakala** ile Büyülü Çekiç, dükkân, bıçak, envanter ve onay penceresi hedeflerini kaydedin. Önce envanter başlığını, sonra I ve II sekmelerini **her birinin kendi sayfası açıkken** kaydedin. Araç seçim alanını ve gerektiğinde tıklama noktasını işaretlemenizi ister.
3. Satıcı ve çekiç örneklerini kaydedince **Algılamayı kontrol et** ile bu hedefleri doğrulayın. Tam döngü için listedeki tüm gerekli şablonlar kayıtlı olmalıdır. Yeni alışa geçilebilmesi için Büyülü Çekiç envanter II'de bulunmalıdır.
4. **Başlat** alış ve sökme döngüsünü çalıştırır. **Durdur (F6)** ile durdurabilir, **Ana menüye dön** ile diğer moda geçebilirsiniz. Pencere boyutu değişirse örnekleri yeni boyutta tekrar kontrol edin.

## Geliştirme ve doğrulama

| Bir değişiklik yapmak istediğinizde | Başlangıç noktası |
| --- | --- |
| Balık tutma sırası, filtre kararları, mini oyun | `Services/AutomationEngine.cs`, `Services/FishingDecisions.cs`, `Services/MiniGameSession.cs` |
| Görüntü eşleştirme ve yerel girdiler | `Services/ScreenVisionService.cs`, `Services/InputSimulatorService.cs` |
| Enerji şablonları, envanter geçişleri, satıcı algılama | `EnergyWindow.cs`, `Services/EnergyCalibration.cs`, `Services/EnergyAutomation.cs` |
| Balık paneli ve bilgisayarda çalışan arayüz servisi | `ShellWindow.cs`, `wwwroot/`, `Services/LocalAgentServer.cs` |

Değişiklikten sonra yukarıdaki Release derlemesini ve bağımsız kararlılık kontrollerini çalıştırın.

```powershell
dotnet run --project .\tools\StabilityChecks\StabilityChecks.csproj -c Release
```

Katkı için iyi başlangıçlar arasında farklı DPI değerlerinde yanlış eşleşmeleri örnek görüntülerle test etmek, eksik şablonlarda daha açıklayıcı hata vermek ve **F6** ile durdurmanın bekleyen işlemleri sonlandırdığını doğrulamak var. Değişiklik açıklamasına hangi modda neyi denediğinizi ve gözlemlediğiniz sonucu yazın.

## Yapay zekâ ile geliştirme

Bir kod asistanına ilgili modu, yeniden üretme adımlarını, beklenen ve gözlenen sonucu verin. Örnek istek:

> Enerji modunda envanter II'yi seçtiğimde I. sayfanın şablonu eşleşiyor. Windows ekran ölçeğim %125. Önceki ve sonraki durumu içeren, kişisel bilgilerden arındırılmış iki kırpılmış görüntü ekledim. EnergyCalibration ve envanter sayfası seçim kodunu incele. Sorunu açıklayan en küçük değişikliği öner ve doğru sekmenin seçildiğini nasıl doğruladığını göster.

Tanılama için birkaç ilgili olay satırı yeterlidir. Bilgisayarınızdaki `runtime.json` yerel servisin oturum belirtecini, enerji kalibrasyonu ise ekrandan aldığınız kesitleri içerir. Asistana veya GitHub sorun kaydına yalnızca sorunla ilgili, paylaşılabilir kısımları ekleyin.

## Lisans

Bu proje için yazılmış kaynak kod MIT lisansıyla sunulur. Üçüncü taraf kütüphaneler ve görseller kendi hak sahiplerinin koşullarına tabidir. [MIT lisansı](LICENSE)
