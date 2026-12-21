using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ViaVerba;

/// <summary>Okno Autor: autori, podpora vyvoja (QR), kontakt, licencia programu a licencie pouzitych kniznic.</summary>
public class AboutWindow : Window
{
    private const int QrSize = 37;
    private const string QrPath = "M0,0h1v1h-1zM1,0h1v1h-1zM2,0h1v1h-1zM3,0h1v1h-1zM4,0h1v1h-1zM5,0h1v1h-1zM6,0h1v1h-1zM8,0h1v1h-1zM12,0h1v1h-1zM13,0h1v1h-1zM15,0h1v1h-1zM17,0h1v1h-1zM18,0h1v1h-1zM21,0h1v1h-1zM22,0h1v1h-1zM23,0h1v1h-1zM24,0h1v1h-1zM25,0h1v1h-1zM26,0h1v1h-1zM27,0h1v1h-1zM30,0h1v1h-1zM31,0h1v1h-1zM32,0h1v1h-1zM33,0h1v1h-1zM34,0h1v1h-1zM35,0h1v1h-1zM36,0h1v1h-1zM0,1h1v1h-1zM6,1h1v1h-1zM8,1h1v1h-1zM10,1h1v1h-1zM12,1h1v1h-1zM15,1h1v1h-1zM16,1h1v1h-1zM18,1h1v1h-1zM19,1h1v1h-1zM20,1h1v1h-1zM23,1h1v1h-1zM24,1h1v1h-1zM27,1h1v1h-1zM28,1h1v1h-1zM30,1h1v1h-1zM36,1h1v1h-1zM0,2h1v1h-1zM2,2h1v1h-1zM3,2h1v1h-1zM4,2h1v1h-1zM6,2h1v1h-1zM11,2h1v1h-1zM12,2h1v1h-1zM13,2h1v1h-1zM15,2h1v1h-1zM16,2h1v1h-1zM18,2h1v1h-1zM20,2h1v1h-1zM21,2h1v1h-1zM22,2h1v1h-1zM24,2h1v1h-1zM26,2h1v1h-1zM27,2h1v1h-1zM30,2h1v1h-1zM32,2h1v1h-1zM33,2h1v1h-1zM34,2h1v1h-1zM36,2h1v1h-1zM0,3h1v1h-1zM2,3h1v1h-1zM3,3h1v1h-1zM4,3h1v1h-1zM6,3h1v1h-1zM8,3h1v1h-1zM9,3h1v1h-1zM10,3h1v1h-1zM15,3h1v1h-1zM16,3h1v1h-1zM17,3h1v1h-1zM18,3h1v1h-1zM19,3h1v1h-1zM22,3h1v1h-1zM23,3h1v1h-1zM26,3h1v1h-1zM27,3h1v1h-1zM30,3h1v1h-1zM32,3h1v1h-1zM33,3h1v1h-1zM34,3h1v1h-1zM36,3h1v1h-1zM0,4h1v1h-1zM2,4h1v1h-1zM3,4h1v1h-1zM4,4h1v1h-1zM6,4h1v1h-1zM8,4h1v1h-1zM10,4h1v1h-1zM11,4h1v1h-1zM14,4h1v1h-1zM19,4h1v1h-1zM21,4h1v1h-1zM22,4h1v1h-1zM26,4h1v1h-1zM27,4h1v1h-1zM30,4h1v1h-1zM32,4h1v1h-1zM33,4h1v1h-1zM34,4h1v1h-1zM36,4h1v1h-1zM0,5h1v1h-1zM6,5h1v1h-1zM8,5h1v1h-1zM10,5h1v1h-1zM12,5h1v1h-1zM16,5h1v1h-1zM17,5h1v1h-1zM27,5h1v1h-1zM28,5h1v1h-1zM30,5h1v1h-1zM36,5h1v1h-1zM0,6h1v1h-1zM1,6h1v1h-1zM2,6h1v1h-1zM3,6h1v1h-1zM4,6h1v1h-1zM5,6h1v1h-1zM6,6h1v1h-1zM8,6h1v1h-1zM10,6h1v1h-1zM12,6h1v1h-1zM14,6h1v1h-1zM16,6h1v1h-1zM18,6h1v1h-1zM20,6h1v1h-1zM22,6h1v1h-1zM24,6h1v1h-1zM26,6h1v1h-1zM28,6h1v1h-1zM30,6h1v1h-1zM31,6h1v1h-1zM32,6h1v1h-1zM33,6h1v1h-1zM34,6h1v1h-1zM35,6h1v1h-1zM36,6h1v1h-1zM9,7h1v1h-1zM10,7h1v1h-1zM12,7h1v1h-1zM16,7h1v1h-1zM18,7h1v1h-1zM21,7h1v1h-1zM22,7h1v1h-1zM23,7h1v1h-1zM25,7h1v1h-1zM3,8h1v1h-1zM6,8h1v1h-1zM10,8h1v1h-1zM11,8h1v1h-1zM12,8h1v1h-1zM15,8h1v1h-1zM17,8h1v1h-1zM20,8h1v1h-1zM22,8h1v1h-1zM23,8h1v1h-1zM24,8h1v1h-1zM26,8h1v1h-1zM27,8h1v1h-1zM31,8h1v1h-1zM32,8h1v1h-1zM33,8h1v1h-1zM35,8h1v1h-1zM36,8h1v1h-1zM2,9h1v1h-1zM3,9h1v1h-1zM5,9h1v1h-1zM7,9h1v1h-1zM9,9h1v1h-1zM11,9h1v1h-1zM17,9h1v1h-1zM18,9h1v1h-1zM19,9h1v1h-1zM21,9h1v1h-1zM22,9h1v1h-1zM23,9h1v1h-1zM27,9h1v1h-1zM29,9h1v1h-1zM30,9h1v1h-1zM33,9h1v1h-1zM35,9h1v1h-1zM36,9h1v1h-1zM1,10h1v1h-1zM2,10h1v1h-1zM4,10h1v1h-1zM6,10h1v1h-1zM8,10h1v1h-1zM9,10h1v1h-1zM11,10h1v1h-1zM15,10h1v1h-1zM17,10h1v1h-1zM18,10h1v1h-1zM21,10h1v1h-1zM23,10h1v1h-1zM24,10h1v1h-1zM28,10h1v1h-1zM30,10h1v1h-1zM33,10h1v1h-1zM35,10h1v1h-1zM36,10h1v1h-1zM3,11h1v1h-1zM5,11h1v1h-1zM7,11h1v1h-1zM8,11h1v1h-1zM9,11h1v1h-1zM10,11h1v1h-1zM11,11h1v1h-1zM13,11h1v1h-1zM15,11h1v1h-1zM16,11h1v1h-1zM18,11h1v1h-1zM19,11h1v1h-1zM22,11h1v1h-1zM23,11h1v1h-1zM25,11h1v1h-1zM27,11h1v1h-1zM33,11h1v1h-1zM35,11h1v1h-1zM36,11h1v1h-1zM1,12h1v1h-1zM2,12h1v1h-1zM3,12h1v1h-1zM6,12h1v1h-1zM9,12h1v1h-1zM11,12h1v1h-1zM13,12h1v1h-1zM14,12h1v1h-1zM15,12h1v1h-1zM16,12h1v1h-1zM19,12h1v1h-1zM20,12h1v1h-1zM21,12h1v1h-1zM24,12h1v1h-1zM25,12h1v1h-1zM28,12h1v1h-1zM29,12h1v1h-1zM30,12h1v1h-1zM31,12h1v1h-1zM36,12h1v1h-1zM2,13h1v1h-1zM3,13h1v1h-1zM4,13h1v1h-1zM5,13h1v1h-1zM7,13h1v1h-1zM9,13h1v1h-1zM12,13h1v1h-1zM13,13h1v1h-1zM14,13h1v1h-1zM17,13h1v1h-1zM19,13h1v1h-1zM21,13h1v1h-1zM23,13h1v1h-1zM30,13h1v1h-1zM31,13h1v1h-1zM33,13h1v1h-1zM35,13h1v1h-1zM36,13h1v1h-1zM1,14h1v1h-1zM2,14h1v1h-1zM4,14h1v1h-1zM6,14h1v1h-1zM8,14h1v1h-1zM9,14h1v1h-1zM11,14h1v1h-1zM17,14h1v1h-1zM19,14h1v1h-1zM20,14h1v1h-1zM21,14h1v1h-1zM26,14h1v1h-1zM29,14h1v1h-1zM30,14h1v1h-1zM31,14h1v1h-1zM32,14h1v1h-1zM34,14h1v1h-1zM36,14h1v1h-1zM2,15h1v1h-1zM3,15h1v1h-1zM5,15h1v1h-1zM7,15h1v1h-1zM8,15h1v1h-1zM9,15h1v1h-1zM10,15h1v1h-1zM12,15h1v1h-1zM13,15h1v1h-1zM14,15h1v1h-1zM17,15h1v1h-1zM18,15h1v1h-1zM22,15h1v1h-1zM23,15h1v1h-1zM24,15h1v1h-1zM25,15h1v1h-1zM26,15h1v1h-1zM27,15h1v1h-1zM30,15h1v1h-1zM32,15h1v1h-1zM1,16h1v1h-1zM3,16h1v1h-1zM6,16h1v1h-1zM7,16h1v1h-1zM8,16h1v1h-1zM9,16h1v1h-1zM10,16h1v1h-1zM11,16h1v1h-1zM15,16h1v1h-1zM17,16h1v1h-1zM18,16h1v1h-1zM19,16h1v1h-1zM22,16h1v1h-1zM23,16h1v1h-1zM24,16h1v1h-1zM29,16h1v1h-1zM30,16h1v1h-1zM31,16h1v1h-1zM33,16h1v1h-1zM34,16h1v1h-1zM0,17h1v1h-1zM2,17h1v1h-1zM4,17h1v1h-1zM11,17h1v1h-1zM14,17h1v1h-1zM16,17h1v1h-1zM18,17h1v1h-1zM19,17h1v1h-1zM20,17h1v1h-1zM21,17h1v1h-1zM26,17h1v1h-1zM28,17h1v1h-1zM30,17h1v1h-1zM32,17h1v1h-1zM34,17h1v1h-1zM36,17h1v1h-1zM0,18h1v1h-1zM1,18h1v1h-1zM3,18h1v1h-1zM5,18h1v1h-1zM6,18h1v1h-1zM9,18h1v1h-1zM11,18h1v1h-1zM12,18h1v1h-1zM13,18h1v1h-1zM14,18h1v1h-1zM15,18h1v1h-1zM20,18h1v1h-1zM22,18h1v1h-1zM28,18h1v1h-1zM29,18h1v1h-1zM30,18h1v1h-1zM31,18h1v1h-1zM32,18h1v1h-1zM33,18h1v1h-1zM34,18h1v1h-1zM35,18h1v1h-1zM36,18h1v1h-1zM1,19h1v1h-1zM3,19h1v1h-1zM5,19h1v1h-1zM7,19h1v1h-1zM10,19h1v1h-1zM11,19h1v1h-1zM13,19h1v1h-1zM14,19h1v1h-1zM17,19h1v1h-1zM18,19h1v1h-1zM19,19h1v1h-1zM21,19h1v1h-1zM26,19h1v1h-1zM29,19h1v1h-1zM30,19h1v1h-1zM34,19h1v1h-1zM35,19h1v1h-1zM36,19h1v1h-1zM1,20h1v1h-1zM2,20h1v1h-1zM5,20h1v1h-1zM6,20h1v1h-1zM8,20h1v1h-1zM9,20h1v1h-1zM11,20h1v1h-1zM12,20h1v1h-1zM14,20h1v1h-1zM15,20h1v1h-1zM18,20h1v1h-1zM19,20h1v1h-1zM20,20h1v1h-1zM25,20h1v1h-1zM26,20h1v1h-1zM28,20h1v1h-1zM30,20h1v1h-1zM31,20h1v1h-1zM32,20h1v1h-1zM36,20h1v1h-1zM2,21h1v1h-1zM3,21h1v1h-1zM4,21h1v1h-1zM5,21h1v1h-1zM7,21h1v1h-1zM9,21h1v1h-1zM11,21h1v1h-1zM14,21h1v1h-1zM18,21h1v1h-1zM19,21h1v1h-1zM21,21h1v1h-1zM23,21h1v1h-1zM25,21h1v1h-1zM29,21h1v1h-1zM30,21h1v1h-1zM34,21h1v1h-1zM35,21h1v1h-1zM36,21h1v1h-1zM1,22h1v1h-1zM5,22h1v1h-1zM6,22h1v1h-1zM7,22h1v1h-1zM10,22h1v1h-1zM14,22h1v1h-1zM16,22h1v1h-1zM19,22h1v1h-1zM21,22h1v1h-1zM22,22h1v1h-1zM23,22h1v1h-1zM24,22h1v1h-1zM25,22h1v1h-1zM26,22h1v1h-1zM29,22h1v1h-1zM31,22h1v1h-1zM32,22h1v1h-1zM33,22h1v1h-1zM34,22h1v1h-1zM35,22h1v1h-1zM36,22h1v1h-1zM0,23h1v1h-1zM1,23h1v1h-1zM3,23h1v1h-1zM4,23h1v1h-1zM7,23h1v1h-1zM8,23h1v1h-1zM10,23h1v1h-1zM12,23h1v1h-1zM13,23h1v1h-1zM14,23h1v1h-1zM15,23h1v1h-1zM16,23h1v1h-1zM18,23h1v1h-1zM20,23h1v1h-1zM24,23h1v1h-1zM25,23h1v1h-1zM29,23h1v1h-1zM32,23h1v1h-1zM35,23h1v1h-1zM0,24h1v1h-1zM1,24h1v1h-1zM3,24h1v1h-1zM4,24h1v1h-1zM6,24h1v1h-1zM9,24h1v1h-1zM15,24h1v1h-1zM21,24h1v1h-1zM26,24h1v1h-1zM27,24h1v1h-1zM28,24h1v1h-1zM30,24h1v1h-1zM1,25h1v1h-1zM2,25h1v1h-1zM5,25h1v1h-1zM8,25h1v1h-1zM10,25h1v1h-1zM11,25h1v1h-1zM13,25h1v1h-1zM17,25h1v1h-1zM20,25h1v1h-1zM22,25h1v1h-1zM23,25h1v1h-1zM26,25h1v1h-1zM27,25h1v1h-1zM29,25h1v1h-1zM31,25h1v1h-1zM35,25h1v1h-1zM36,25h1v1h-1zM0,26h1v1h-1zM2,26h1v1h-1zM3,26h1v1h-1zM6,26h1v1h-1zM7,26h1v1h-1zM8,26h1v1h-1zM10,26h1v1h-1zM11,26h1v1h-1zM13,26h1v1h-1zM15,26h1v1h-1zM16,26h1v1h-1zM18,26h1v1h-1zM19,26h1v1h-1zM20,26h1v1h-1zM21,26h1v1h-1zM23,26h1v1h-1zM25,26h1v1h-1zM27,26h1v1h-1zM28,26h1v1h-1zM29,26h1v1h-1zM30,26h1v1h-1zM31,26h1v1h-1zM32,26h1v1h-1zM36,26h1v1h-1zM1,27h1v1h-1zM3,27h1v1h-1zM4,27h1v1h-1zM9,27h1v1h-1zM12,27h1v1h-1zM13,27h1v1h-1zM14,27h1v1h-1zM17,27h1v1h-1zM18,27h1v1h-1zM19,27h1v1h-1zM21,27h1v1h-1zM22,27h1v1h-1zM23,27h1v1h-1zM25,27h1v1h-1zM28,27h1v1h-1zM30,27h1v1h-1zM31,27h1v1h-1zM35,27h1v1h-1zM36,27h1v1h-1zM0,28h1v1h-1zM1,28h1v1h-1zM2,28h1v1h-1zM4,28h1v1h-1zM6,28h1v1h-1zM8,28h1v1h-1zM9,28h1v1h-1zM13,28h1v1h-1zM19,28h1v1h-1zM21,28h1v1h-1zM24,28h1v1h-1zM27,28h1v1h-1zM28,28h1v1h-1zM29,28h1v1h-1zM30,28h1v1h-1zM31,28h1v1h-1zM32,28h1v1h-1zM34,28h1v1h-1zM35,28h1v1h-1zM8,29h1v1h-1zM9,29h1v1h-1zM13,29h1v1h-1zM14,29h1v1h-1zM15,29h1v1h-1zM21,29h1v1h-1zM23,29h1v1h-1zM24,29h1v1h-1zM25,29h1v1h-1zM27,29h1v1h-1zM28,29h1v1h-1zM32,29h1v1h-1zM35,29h1v1h-1zM36,29h1v1h-1zM0,30h1v1h-1zM1,30h1v1h-1zM2,30h1v1h-1zM3,30h1v1h-1zM4,30h1v1h-1zM5,30h1v1h-1zM6,30h1v1h-1zM10,30h1v1h-1zM12,30h1v1h-1zM15,30h1v1h-1zM16,30h1v1h-1zM21,30h1v1h-1zM22,30h1v1h-1zM27,30h1v1h-1zM28,30h1v1h-1zM30,30h1v1h-1zM32,30h1v1h-1zM34,30h1v1h-1zM35,30h1v1h-1zM36,30h1v1h-1zM0,31h1v1h-1zM6,31h1v1h-1zM9,31h1v1h-1zM14,31h1v1h-1zM15,31h1v1h-1zM16,31h1v1h-1zM17,31h1v1h-1zM19,31h1v1h-1zM20,31h1v1h-1zM21,31h1v1h-1zM24,31h1v1h-1zM26,31h1v1h-1zM28,31h1v1h-1zM32,31h1v1h-1zM34,31h1v1h-1zM0,32h1v1h-1zM2,32h1v1h-1zM3,32h1v1h-1zM4,32h1v1h-1zM6,32h1v1h-1zM10,32h1v1h-1zM12,32h1v1h-1zM16,32h1v1h-1zM17,32h1v1h-1zM21,32h1v1h-1zM22,32h1v1h-1zM23,32h1v1h-1zM24,32h1v1h-1zM25,32h1v1h-1zM28,32h1v1h-1zM29,32h1v1h-1zM30,32h1v1h-1zM31,32h1v1h-1zM32,32h1v1h-1zM33,32h1v1h-1zM36,32h1v1h-1zM0,33h1v1h-1zM2,33h1v1h-1zM3,33h1v1h-1zM4,33h1v1h-1zM6,33h1v1h-1zM8,33h1v1h-1zM9,33h1v1h-1zM11,33h1v1h-1zM12,33h1v1h-1zM13,33h1v1h-1zM14,33h1v1h-1zM15,33h1v1h-1zM18,33h1v1h-1zM19,33h1v1h-1zM20,33h1v1h-1zM21,33h1v1h-1zM23,33h1v1h-1zM24,33h1v1h-1zM25,33h1v1h-1zM29,33h1v1h-1zM31,33h1v1h-1zM32,33h1v1h-1zM35,33h1v1h-1zM36,33h1v1h-1zM0,34h1v1h-1zM2,34h1v1h-1zM3,34h1v1h-1zM4,34h1v1h-1zM6,34h1v1h-1zM9,34h1v1h-1zM14,34h1v1h-1zM15,34h1v1h-1zM19,34h1v1h-1zM20,34h1v1h-1zM22,34h1v1h-1zM23,34h1v1h-1zM24,34h1v1h-1zM25,34h1v1h-1zM26,34h1v1h-1zM28,34h1v1h-1zM29,34h1v1h-1zM31,34h1v1h-1zM32,34h1v1h-1zM33,34h1v1h-1zM36,34h1v1h-1zM0,35h1v1h-1zM6,35h1v1h-1zM10,35h1v1h-1zM11,35h1v1h-1zM12,35h1v1h-1zM15,35h1v1h-1zM17,35h1v1h-1zM18,35h1v1h-1zM19,35h1v1h-1zM23,35h1v1h-1zM24,35h1v1h-1zM25,35h1v1h-1zM27,35h1v1h-1zM28,35h1v1h-1zM29,35h1v1h-1zM30,35h1v1h-1zM32,35h1v1h-1zM0,36h1v1h-1zM1,36h1v1h-1zM2,36h1v1h-1zM3,36h1v1h-1zM4,36h1v1h-1zM5,36h1v1h-1zM6,36h1v1h-1zM9,36h1v1h-1zM11,36h1v1h-1zM13,36h1v1h-1zM16,36h1v1h-1zM17,36h1v1h-1zM21,36h1v1h-1zM22,36h1v1h-1zM23,36h1v1h-1zM24,36h1v1h-1zM25,36h1v1h-1zM27,36h1v1h-1zM28,36h1v1h-1zM29,36h1v1h-1zM31,36h1v1h-1zM35,36h1v1h-1zM36,36h1v1h-1z";
    private const string Bmc = "https://buymeacoffee.com/viaimagia.com";

    public AboutWindow(string? licensedTo = null, ViaVerba.Services.UpdateService? updates = null, ViaVerba.Models.AppSettings? settings = null, Action? save = null)
    {
        Title = "O programe " + AppVersion.Display; Width = 760; Height = 720; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White; ShowInTaskbar = false;
        var root = new DockPanel { Margin = new Thickness(16) };
        var close = new Button { Content = "Zavrieť", Style = (Style)FindResource("PrimaryBtn"), HorizontalAlignment = HorizontalAlignment.Right, IsCancel = true, IsDefault = true, Margin = new Thickness(0, 12, 0, 0) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);
        var sp = new StackPanel();

        // Autori
        var authors = Card("AUTORI", "© 2026 VIAIMAGIA.COM, Claude & Gemini", out var a);
        var people = new WrapPanel { Margin = new Thickness(14, 12, 14, 12) };
        people.Children.Add(Person("VI", "VIAIMAGIA.COM", "Návrh, vývoj a nasadenie"));
        people.Children.Add(Person("C", "Claude", "Spoluautor návrhu a kódu · AI asistent od Anthropic"));
        people.Children.Add(Person("G", "Gemini", "Spoluautor návrhu · AI asistent od Google"));
        a.Children.Add(people);

        var sup = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEA)) };
        var qr = new Grid { Width = 112, Height = 112 };
        qr.Children.Add(new Viewbox { Child = new Canvas { Width = QrSize, Height = QrSize, Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse(QrPath), Fill = Brushes.Black } } } });
        qr.Children.Add(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xDD, 0x00)), BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Child = new TextBlock { Text = "☕", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        var qrBox = new Border { Child = qr, Background = Brushes.White, BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(8), Margin = new Thickness(14) };
        DockPanel.SetDock(qrBox, Dock.Left); sup.Children.Add(qrBox);
        var st = new StackPanel { Margin = new Thickness(0, 14, 14, 14) };
        st.Children.Add(new TextBlock { Text = "PODPORIŤ VÝVOJ", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Mut") });
        st.Children.Add(new TextBlock { Text = "Via.Verba je vyvíjaná vo voľnom čase. Ak vám pomáha, môžete jej vývoj podporiť kávou.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) });
        var bmc = new Button { Content = "☕  buymeacoffee.com/viaimagia.com", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 7, 14, 7), FontWeight = FontWeights.SemiBold,
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xDD, 0x00)), BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand };
        bmc.Click += (_, _) => Open(Bmc);
        st.Children.Add(bmc);
        st.Children.Add(new TextBlock { Text = "Naskenujte QR kód telefónom alebo kliknite na odkaz (otvorí sa v prehliadači).", FontSize = 11, Foreground = (Brush)FindResource("Mut"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
        sup.Children.Add(st);
        a.Children.Add(sup);
        sp.Children.Add(authors);

        // Podpora
        var podpora = Card("PODPORA", null, out var p);
        var tb = new TextBlock { Margin = new Thickness(14, 10, 14, 10) };
        tb.Inlines.Add("Kontakt: ");
        var link = new Hyperlink(new Run("https://viaimagia.com")) { NavigateUri = new Uri("https://viaimagia.com") };
        link.RequestNavigate += (_, e) => Open(e.Uri.AbsoluteUri);
        tb.Inlines.Add(link);
        p.Children.Add(tb);
        sp.Children.Add(podpora);

        // Licencia programu
        var lic = Card("LICENCIA PROGRAMU", null, out var l);
        var row = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
        var lbl = new TextBlock { Text = "Licencia pre:", VerticalAlignment = VerticalAlignment.Center, Width = 110, Foreground = (Brush)FindResource("Mut") };
        DockPanel.SetDock(lbl, Dock.Left); row.Children.Add(lbl);
        row.Children.Add(new TextBox { IsReadOnly = true, Text = licensedTo ?? "", Padding = new Thickness(5, 4, 5, 4), ToolTip = "Zadáva sa v Nastaveniach → Používateľ (dočasné licencovanie)" });
        l.Children.Add(row);
        sp.Children.Add(lic);

        // Aktualizacie
        if (updates != null && settings != null)
        {
            var upd = Card("AKTUALIZÁCIE", null, out var u);
            var ub = new StackPanel { Margin = new Thickness(14, 10, 14, 10) };
            var status = new TextBlock { Text = updates.Message.Length > 0 ? updates.Message : $"Verzia {AppVersion.Pretty}.", TextWrapping = TextWrapping.Wrap };
            var chk = new Button { Content = "Skontrolovať aktualizácie", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 8, 0, 0) };
            chk.Click += async (_, _) => { chk.IsEnabled = false; status.Text = "Kontrolujem…"; status.Text = await updates.CheckAsync(true); chk.IsEnabled = true; };
            var auto = new CheckBox { Content = "Automaticky kontrolovať novú verziu (po spustení a každé 4 hodiny)", IsChecked = settings.CheckUpdates, Margin = new Thickness(0, 8, 0, 0) };
            auto.Click += (_, _) => { settings.CheckUpdates = auto.IsChecked == true; save?.Invoke(); };
            ub.Children.Add(status); ub.Children.Add(chk); ub.Children.Add(auto);
            ub.Children.Add(new TextBlock { Text = "Kontrola len stiahne verejný súbor verzie z GitHubu, nič o vás sa neodosiela.", FontSize = 11, Foreground = (Brush)FindResource("Mut"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
            u.Children.Add(ub);
            sp.Children.Add(upd);
        }

        // Kniznice
        var libs = Card("POUŽITÉ KNIŽNICE A LICENCIE", null, out var k);
        var g = new Grid { Margin = new Thickness(14, 6, 14, 6) };
        foreach (var w in new[] { 2.2, 0.7, 1.4, 2.2 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        string[][] rows =
        {
            new[] { "Komponent", "Verzia", "Licencia", "Na čo" },
            new[] { ".NET 8 (runtime, WPF)", "8.0", "MIT", "beh programu, okná" },
            new[] { "NAudio", "2.2.1", "MIT", "nahrávanie a prehrávanie zvuku" },
            new[] { "SoundTouch.Net", "2.3.2", "LGPL-2.1-or-later", "rýchlosť bez zmeny výšky hlasu" },
            new[] { "HidSharp", "2.1.0", "Apache-2.0", "tlačidlá mikrofónu (HID)" },
            new[] { "System.Security.Cryptography.ProtectedData", "8.0.0", "MIT", "ochrana uložených hesiel a kľúčov AI" },
            new[] { "Whisper.net (whisper.cpp)", "1.9.1", "MIT", "Whisper v PC: prepis bez internetu; modely ggml (OpenAI Whisper, MIT) sa sťahujú na požiadanie" },
            new[] { "Microsoft Cognitive Services Speech SDK", "1.53.1", "Microsoft Software License", "živý prepis počas diktovania (Azure Speech)" },
        };
        for (int r = 0; r < rows.Length; r++)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < 4; c++)
            {
                var t = new TextBlock { Text = rows[r][c], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 8, 4), FontSize = 12 };
                if (r == 0) { t.FontWeight = FontWeights.SemiBold; t.Foreground = (Brush)FindResource("Mut"); }
                Grid.SetRow(t, r); Grid.SetColumn(t, c); g.Children.Add(t);
            }
        }
        k.Children.Add(g);
        var licDir = System.IO.Path.Combine(AppContext.BaseDirectory, "licenses");
        var foot = new DockPanel { Margin = new Thickness(14, 2, 14, 10) };
        var open = new Button { Content = "Otvoriť texty licencií", Style = (Style)FindResource("ToolBtn"), BorderBrush = (Brush)FindResource("Line"), IsEnabled = Directory.Exists(licDir) };
        open.Click += (_, _) => Open(licDir);
        DockPanel.SetDock(open, Dock.Right); foot.Children.Add(open);
        foot.Children.Add(new TextBlock { Text = "Dekóder DSS/DS2 nie je súčasťou programu; ak sa pridá do priečinka tools, platí jeho vlastná licencia.", FontSize = 11, Foreground = (Brush)FindResource("Mut"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        k.Children.Add(foot);
        sp.Children.Add(libs);

        root.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    private Border Card(string title, string? right, out StackPanel body)
    {
        var outer = new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 12), ClipToBounds = true };
        body = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
        if (right != null) { var rt = new TextBlock { Text = right, FontWeight = FontWeights.SemiBold }; DockPanel.SetDock(rt, Dock.Right); head.Children.Add(rt); }
        head.Children.Add(new TextBlock { Text = title, FontSize = 11, Foreground = (Brush)FindResource("Mut") });
        body.Children.Add(head);
        body.Children.Add(new Border { Height = 1, Background = (Brush)FindResource("Line") });
        outer.Child = body;
        return outer;
    }

    private UIElement Person(string ini, string name, string role)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 4, 28, 4) };
        var c = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = (Brush)FindResource("BrandSoft"), Margin = new Thickness(0, 0, 10, 0),
            Child = new TextBlock { Text = ini, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Brand"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        DockPanel.SetDock(c, Dock.Left); dp.Children.Add(c);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        t.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
        t.Children.Add(new TextBlock { Text = role, FontSize = 12, Foreground = (Brush)FindResource("Mut") });
        dp.Children.Add(t);
        return dp;
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }
}
