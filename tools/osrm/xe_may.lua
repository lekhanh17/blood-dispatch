-- =====================================================================
-- Ho so XE MAY cho OSRM 6.0 - BloodDispatch, muc 6.6
--
-- OSRM khong co san profile xe may. File nay MUON lai toan bo car.lua cua
-- OSRM (xu ly duong mot chieu, cam re, rao chan...) va chi doi nhung gi
-- khac giua xe may va o to o Viet Nam:
--   - Khong vao duong cao toc (motorway / motorway_link).
--   - Doc the motorcycle=* truoc motorcar=* (duong cam xe may, cam o to).
--   - Xe nho: vao duoc hem va duong hep ma o to khong vao duoc.
--   - Toc do trung binh trong do thi thap hon o to tren duong lon, gan
--     bang o to trong hem.
--
-- Cach dung: dat file nay CUNG THU MUC voi car.lua (trong anh Docker la
-- /opt) roi chay osrm-extract -p /opt/xe_may.lua ... Xem README.md.
--
-- OSRM khong biet ket xe: he so gio cao diem nam o may chu BloodDispatch
-- (Dispatch:Routing:RushHours), khong nam o day.
-- =====================================================================

api_version = 4

local car = require('car')

function setup()
  local p = car.setup()

  -- Kich thuoc xe may: rao chan / gioi han chieu rong cho o to khong chan xe may
  p.vehicle_height = 1.5
  p.vehicle_width  = 0.8
  p.vehicle_length = 2.0
  p.vehicle_weight = 250

  -- Xe may doc the motorcycle truoc; motorcar=no khong cam xe may
  p.access_tags_hierarchy = Sequence { 'motorcycle', 'motor_vehicle', 'vehicle', 'access' }
  p.restrictions          = Sequence { 'motorcycle', 'motor_vehicle', 'vehicle' }

  -- Luat Trat tu, an toan giao thong duong bo 2024: xe may khong vao cao toc
  p.avoid['motorway']      = true
  p.avoid['motorway_link'] = true
  p.speeds.highway.motorway      = nil
  p.speeds.highway.motorway_link = nil

  -- Toc do trung binh (km/h) cua xe may trong do thi - da tinh den den do,
  -- giao cat; KHONG tinh ket xe gio cao diem.
  p.speeds.highway.trunk          = 45
  p.speeds.highway.trunk_link     = 30
  p.speeds.highway.primary        = 40
  p.speeds.highway.primary_link   = 25
  p.speeds.highway.secondary      = 35
  p.speeds.highway.secondary_link = 25
  p.speeds.highway.tertiary       = 30
  p.speeds.highway.tertiary_link  = 20
  p.speeds.highway.unclassified   = 25
  p.speeds.highway.residential    = 22
  p.speeds.highway.living_street  = 15
  p.speeds.highway.service        = 15

  -- Hem (service=alley) la duong chinh cua xe may o Viet Nam: gan nhu khong phat
  p.service_penalties.alley = 0.9

  -- Xe may quay dau va re nhanh hon o to
  p.properties.u_turn_penalty = 10
  p.turn_penalty              = 4

  return p
end

return {
  setup        = setup,
  process_way  = car.process_way,
  process_node = car.process_node,
  process_turn = car.process_turn
}
