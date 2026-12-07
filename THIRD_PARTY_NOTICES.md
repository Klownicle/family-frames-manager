# Weather and map sources

The bundled land outline is derived from Natural Earth's `ne_110m_land.geojson`,
rounded to three decimal places and reprojected to an equirectangular map at render time.
Map source: https://github.com/nvkelso/natural-earth-vector/blob/master/geojson/ne_110m_land.geojson
Natural Earth data is public domain: https://www.naturalearthdata.com/about/terms-of-use/
Made with Natural Earth. This is a location selector, not a navigation/boundary reference.

Weather is requested from the open-source Open-Meteo forecast API through the controller.
Data is attributed on the frame and manager: Open-Meteo, CC BY 4.0.
Documentation: https://open-meteo.com/en/docs
Data/API terms: https://open-meteo.com/en/terms
Upstream source: https://github.com/open-meteo/open-meteo
The free API is for non-commercial use. This private family deployment uses the free endpoint.
No Open-Meteo server code is copied into this project. Weather icons are original local vector drawings.
Temperature/wind units are converted and rounded for display; condition codes are mapped to local descriptions.
The selected pin is sent only while weather is enabled; GPS and photo locations are not read.

Location search uses Open-Meteo Geocoding, based on GeoNames (CC BY 4.0).
https://open-meteo.com/en/docs/geocoding-api
https://www.geonames.org/
Only an explicit search sends the typed place query. Selected labels/coordinates are shown;
provider data is filtered, labels bounded and coordinates rounded for the frame display.
