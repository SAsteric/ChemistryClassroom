# Cập nhật 28/10/2026 — trang trí bằng model có sẵn

- Phòng lab: thêm tủ trưng bày sát tường phía tây; góc chuẩn bị với cân phân tích, bàn ngăn kéo và hai tủ treo phía đông; hai tầng kệ dụng cụ sạch.
- Kho: thêm góc vật tư với chén sứ, crucible và kẹp gắp; bàn cùng hai tầng kệ đựng dụng cụ thủy tinh sạch ở tường đối diện tủ hóa chất.
- Toàn bộ model lấy từ Chemistry Lab Items Pack đã có trong project, giữ material nguồn. Bốn bàn chính, đèn và bảng màu đã khôi phục không đổi. Nội thất mới nằm trong `Furniture/Wall_Decor_Existing_Models`.
- Bàn và tủ lớn có collider; kệ treo có collider riêng, vật nhỏ trang trí không cản đường. Đã kiểm tra trực quan mặt trước bàn/tủ, chiều đặt kệ và kích thước kẹp gắp.
- Bản sao scene trước khi thêm đồ: `Library/LabRedesign/Before_Decoration.unity`. Ảnh hiện tại và log kiểm tra nằm tại `Documentation/LabRedesign/`.
- Model mới là đạo cụ trang trí, không bổ sung thao tác sử dụng cân hoặc lấy vật tư.

---

# Cập nhật: khôi phục phong cách gốc theo yêu cầu người dùng

Bản hiện tại thay thế các lựa chọn vật liệu/ánh sáng ghi trong báo cáo thiết kế ban đầu bên dưới.

- Bốn cụm bàn dùng lại 18 bộ phận gốc mỗi cụm: mặt đá, hai bồn rửa, vòi, tủ dưới, tay nắm và vách kính. Giữ kích thước cụm gốc khoảng 4,14 × 1,93 m, mặt bàn cao khoảng 1,17 m; vẫn bố trí 2 × 2. Lối giữa hai cột bàn khoảng 2,96 m.
- Tắt mặt bàn xanh than, tấm lót xanh và các chi tiết bàn tự dựng; giữ chúng trong nhóm tắt `Review_Unclassified/Replaced_Design_Tables`.
- Khôi phục tham chiếu material gốc cho tường, sàn, trần và model nội thất. Khôi phục skybox, ambient, reflection và đèn của bản sao trước thiết kế. Hai đèn chiếu nhẹ riêng trong kho được giữ để đọc nhãn tủ mới.
- Khôi phục mesh trần gốc; bổ sung các tấm cùng mẫu vào phần kho trước đây bị hở. Không thay đổi Project Settings hay material/model nguồn.
- Nguồn đối chiếu là bản sao đã lưu trước khi thiết kế, nay nằm tại `Assets/LabRedesign/Reference/PreRedesignSnapshot.unity`. File `Assets/Scenes/TestMap.unity` không còn ở đường dẫn cũ khi tiếp tục lượt này; không tự dựng lại hoặc ghi đè file đó. Kết quả hash bên dưới là kiểm tra của lượt trước.
- Kiểm tra cuối sau khôi phục: Play Mode đi đủ 10 điểm qua cả hai phòng; mở/đóng hai cánh tủ bằng E đạt; không ghi nhận runtime error trong lượt thử; kiểm tra scene không có missing script hoặc mất tham chiếu chất. Log hiện tại tại `Documentation/LabRedesign/playtest.txt`.
- Cấu hình đèn gốc có cảnh báo Unity tự hạ độ phân giải shadow atlas khi nhiều bóng cùng xuất hiện. Đó là giới hạn còn lại; chưa bake lại lighting cho bố cục mới hoặc đo FPS bản build.

---

## Báo cáo thiết kế ban đầu (lịch sử; phần khác biệt đã được cập nhật ở trên)

# ChemistryLab_Redesign — báo cáo thiết kế

Ngày: 27/10/2026. Unity 6000.6.5f1, URP. Scene: `Assets/Scenes/ChemistryLab_Redesign.unity`.

## Bố cục đã dựng

- Giữ đúng hai phòng và kiến trúc bao quanh hiện có. Phòng lớn là Laboratory; phòng nhỏ là Chemical Storage.
- Laboratory: bốn cụm bàn 3,4 × 1,5 m bố trí 2 × 2; lối đi giữa hai cột bàn rộng khoảng 3,7 m. Bồn rửa sát tường phía tây, khu dụng cụ sạch phía bắc, tủ hút ở góc đông bắc. Có bảng tên phòng và hướng dẫn thao tác.
- Storage: ba tủ kính do người dùng cung cấp đặt dọc tường phía nam, bàn kiểm tra sát phía đông. 27 chai có nhãn công thức, mỗi nhóm có khay riêng; vật dụng văn phòng cũ được giữ trong nhóm tắt.
- Hierarchy phân thành Systems, Environment, Furniture, Lab_Equipment, Chemicals, Decorations, Lighting và Review_Unclassified. Các cụm model cũ không dùng được giữ tại `Review_Unclassified/Original_Layout_Disabled` để có thể phục hồi.

## Model và tài nguyên

Tái sử dụng các prefab/model của pack: shelf showcase, table with drawers, Water Shelf, tap, chair, beaker, Erlenmeyer/Florence flask, test tube/rack, graduated cylinder, forceps, crucible, glass support và boiling liquid stand. Mặt bàn, bảng nhãn, khay, chai trưng bày và vỏ tủ hút được dựng bổ sung từ hình học đơn giản; không tải thêm asset ngoài.

Tủ kính lấy từ `C:/Users/Xuyn/Downloads/Model/Tủ/Untitled.blend`. FBX cũ `Tủ.fbx` chỉ khoảng 4 KB và không chứa mesh. File Blender có thân, hai cửa, hai mặt kính và hai bản lề; không có Action/keyframe được lưu. Vì vậy không cần dựng lại tủ, nhưng không có clip Blender sẵn để nhập.

Bản xuất riêng: `Assets/LabRedesign/Models/Cabinet/ChemicalCabinet.fbx`; prefab: `Assets/LabRedesign/Prefabs/ChemicalStorageCabinet.prefab`. Giữ các cánh tủ độc lập; thêm pivot chuẩn trục Y và tái sử dụng `DoorController` có sẵn để mở/đóng bằng E. Kính dùng material URP trong suốt riêng. Kích thước mỗi instance khoảng 1,5 × 2,35 × 0,58 m.

Đã xử lý mặt suy biến và mặt chồng gây nhấp nháy trong bản xuất. QA Blender đạt, 6.563 tam giác, còn cảnh báo các mặt lưng kín đối nhau tại vài mối ghép; không có lỗi z-fighting theo phép kiểm tra. Bản FBX nhập lại giữ đủ 5 mesh và 2 bản lề. File Blender/FBX nguồn không bị ghi đè.

## Hành vi và kiểm tra thực tế

- Đã chạy Play Mode với FirstPersonController hiện có: đi qua 10 điểm, đủ hai phòng, không mắc bàn/tường và không rơi xuyên sàn.
- Cửa nối phòng mở khi Player đi vào. Sửa pivot tại scene instance, giữ component và model nguồn; cửa dùng vùng trigger như hệ thống hiện có.
- Phím E mở cả hai cánh tủ khoảng 100°, bấm lần nữa đóng về góc gốc. Kiểm tra chạy qua Input System thật.
- Kiểm tra scene không có missing script, không có material lỗi hoặc tham chiếu SubstanceData bị mất. Một camera hoạt động. Sáu đèn mới, chỉ hai đèn tạo bóng realtime. Sàn dùng material riêng giảm độ bóng; font bảng nhãn được tách riêng để không làm đổi font chung.
- Không sửa script FPS, DoorController, dữ liệu hợp chất/phản ứng hoặc hệ thống nhiệm vụ. Trong scene được kiểm tra không có chuỗi nhiệm vụ/thí nghiệm tương tác hoàn chỉnh để kiểm thử; chai mới là đối tượng trưng bày gắn tham chiếu dữ liệu, chưa phải vật phẩm có thể cầm/rót.
- Tủ hút và bồn rửa là nội thất; không thêm mô phỏng hút khí hay dòng nước. Chưa đo FPS trên máy cấu hình phổ thông hoặc build phát hành. Ánh sáng dùng realtime, chưa bake lightmap.
- Có một thông báo bảo vệ của công cụ khi lưu trong lúc Play Mode đang mở; công cụ đã từ chối sửa scene lúc đó. Sau khi thoát Play, lệnh hoàn thiện đã chạy thành công và lưu scene. Đây không phải lỗi runtime của map.
- Console còn cảnh báo import `MaterialLocation.External is obsolete` từ các FBX của pack cũ; không sửa hàng loạt importer nguồn.

## Nhóm hóa chất

Tủ 01 chứa các mẫu rắn NaCl, CaCO3, Al2O3; tủ 02 chứa muối kim loại CuSO4, FeSO4, ZnCl2; tủ 03 chứa MgO, Fe2O3, Al2O3. Các công thức được nối với dữ liệu sẵn có và đặt trên khay riêng; không xếp chất cháy, acid/base đậm đặc hay chất oxy hóa mạnh trong các tủ kính này.

Đây là bố trí cho mô phỏng; dữ liệu hiện có không đủ SDS, nồng độ và dạng hydrate để chứng nhận lưu trữ thực tế. Nguyên tắc tách nhóm tương thích tham khảo [Princeton EHS — Chemical Storage](https://ehs.princeton.edu/laboratory-research/chemical-safety/storage). Bảng trong kho nhắc kiểm tra nhãn và SDS.

## Phạm vi thay đổi và bảo toàn

- Scene mới và tài nguyên riêng trong `Assets/LabRedesign/`.
- Công cụ authoring/kiểm tra trong `Assets/Editor/LabRedesign*.cs`, không nằm trong player build.
- `TestMap.unity` được kiểm tra SHA-256 so với trước khi làm: `15A3FCA01C61157A9A4FD9B832A1A74C0D280049C1EF780B41125B7F6CC883C6`.
- Bản sao scene trước khi dựng nằm tại `C:/Users/Xuyn/Documents/ChatGPT/Lab/redesign_backup/ChemistryLab_Redesign.before.unity`.
- Các thay đổi ProjectSettings/URP global settings đã có trước khi bắt đầu được giữ nguyên. Không commit hoặc push.
- Khi khởi chạy Blender lần đầu, addon MCP sẵn có tự chạy cài phụ thuộc Python. Đã dừng phiên đó và chuyển sang Blender factory-startup, tắt auto-exec cho các lần xử lý tiếp theo. Không gỡ các gói dùng chung của môi trường Blender.

## Cách xem trong Unity

1. Mở scene `Assets/Scenes/ChemistryLab_Redesign.unity`.
2. Nhấn Play, bấm vào Game View, dùng WASD và chuột.
3. Đi qua cửa sang kho, đứng gần và nhìn vào một tủ rồi bấm E để mở/đóng.
4. Dừng Play trước khi chỉnh sửa bố cục. Mở các nhóm Furniture, Lab_Equipment và Chemicals để tiếp tục thiết kế.

Log kiểm tra chi tiết nằm tại `Library/LabRedesign/playtest.txt`, `validation.txt` và `geometry.txt`; bản sao bền vững cùng ảnh tổng quan nằm trong `Documentation/LabRedesign/`.
